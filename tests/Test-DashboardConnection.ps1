#requires -Version 5.1
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$Preview
)

$ErrorActionPreference = 'Stop'
$workspace = Split-Path -Parent $PSScriptRoot
$platformOutput = "bin\x64\$Configuration\net10.0-windows10.0.19041.0\win-x64\publish"
$uiPath = Join-Path $workspace "src\AgentGuard.UI\$platformOutput\AgentGuard.UI.exe"
$daemonPath = Join-Path $workspace "src\AgentGuard.Daemon\$platformOutput\AgentGuard.Daemon.exe"

$drive = Split-Path $workspace -Qualifier
$component = if ($env:AGENTGUARD_COMPONENT) { $env:AGENTGUARD_COMPONENT } else { Join-Path $drive 'Component' }
$dotnetRoot = if ($env:AGENTGUARD_DOTNET_ROOT) { $env:AGENTGUARD_DOTNET_ROOT } elseif (Test-Path (Join-Path $component 'dotnet\dotnet.exe')) { Join-Path $component 'dotnet' } else { $null }
if ($dotnetRoot) {
    $env:DOTNET_ROOT = $dotnetRoot
    $env:DOTNET_ROOT_X64 = $dotnetRoot
}
$tempDir = Join-Path $component 'temp'
if (Test-Path -LiteralPath $tempDir) {
    $env:TEMP = $tempDir
    $env:TMP = $tempDir
}
$env:AGENTGUARD_DATA_ROOT = Join-Path $workspace ('.agentguard\smoke-' + [Guid]::NewGuid().ToString('N'))

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$owned = [Collections.Generic.List[Diagnostics.Process]]::new()

function Start-Application([string]$Path, [switch]$ConsoleApp) {
    $startup = [Diagnostics.ProcessStartInfo]::new($Path)
    $startup.UseShellExecute = $false
    $startup.WorkingDirectory = Split-Path -Parent $Path
    $startup.CreateNoWindow = $ConsoleApp.IsPresent
    $startup.RedirectStandardError = $ConsoleApp.IsPresent
    $process = [Diagnostics.Process]::Start($startup)
    $owned.Add($process)
    return $process
}

function Wait-DashboardState([Diagnostics.Process]$Dashboard, [string]$State, [int]$DaemonId = 0) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $lastState = 'No window'
    $lastDetails = ''
    $stateId = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, 'DaemonConnectionStatus')
    $detailsId = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, 'DaemonDetails')

    while ($timer.Elapsed.TotalSeconds -lt 20) {
        $Dashboard.Refresh()
        if ($Dashboard.HasExited) { throw "Dashboard exited ($($Dashboard.ExitCode))." }
        if ($Dashboard.MainWindowHandle -ne [IntPtr]::Zero) {
            $window = [Windows.Automation.AutomationElement]::FromHandle($Dashboard.MainWindowHandle)
            $stateElement = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $stateId)
            $detailsElement = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $detailsId)
            if ($null -ne $stateElement) { $lastState = $stateElement.Current.ItemStatus }
            if ($null -ne $detailsElement) { $lastDetails = $detailsElement.Current.Name }
            if ($lastState -eq $State -and (!$DaemonId -or $lastDetails -match "\bPID $DaemonId\b")) {
                Write-Host "$lastState - $lastDetails"
                return
            }
        }
        Start-Sleep -Milliseconds 250
    }

    throw "Expected $State and daemon PID $DaemonId. Found '$lastState' and '$lastDetails'."
}

try {
    $dashboard = Start-Application $uiPath
    Wait-DashboardState $dashboard 'Disconnected'
    $window = [Windows.Automation.AutomationElement]::FromHandle($dashboard.MainWindowHandle)
    $setupId=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'FinishSetup')
    $setup=$window.FindFirst([Windows.Automation.TreeScope]::Descendants,$setupId)
    if (!$setup) {throw 'Expected initial setup.'}
    $skipId=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'SkipSetup')
    $window.FindFirst([Windows.Automation.TreeScope]::Descendants,$skipId).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 400

    $daemon = Start-Application $daemonPath -ConsoleApp
    if ($daemon.WaitForExit(350)) { throw $daemon.StandardError.ReadToEnd() }
    Wait-DashboardState $dashboard 'Connected' $daemon.Id
    $window = [Windows.Automation.AutomationElement]::FromHandle($dashboard.MainWindowHandle)
    foreach ($field in 'ProcessSummary','Agents','Disks') {
        $condition = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::AutomationIdProperty, $field)
        $timer = [Diagnostics.Stopwatch]::StartNew()
        do {
            $item = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
            $value = $item.Current.Name
            if ($value -and $value -notlike 'Reading Windows*' -and
                ($field -ne 'ProcessSummary' -or $value -like '*MB/min*') -and
                ($field -ne 'Agents' -or $value -like '*Codex*')) { break }
            Start-Sleep -Milliseconds 400
        } while ($timer.Elapsed.TotalSeconds -lt 20)
        if (!$value -or $value -like 'Reading Windows*' -or
            ($field -eq 'ProcessSummary' -and $value -notlike '*MB/min*') -or
            ($field -eq 'Agents' -and ($value -notlike '*Codex*' -or $value -notlike '*Antigravity*'))) {
            throw "Missing or incomplete monitoring field $field."
        }
        Write-Host "Verified $field."
    }
    $daemon.Refresh()
    Write-Host ("Daemon snapshot: {0:N1} MiB working set, {1:N1} MiB private bytes." -f
        ($daemon.WorkingSet64 / 1MB), ($daemon.PrivateMemorySize64 / 1MB))

    function Find-DashboardControl([string]$Id) {
        $condition = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
        $element = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -eq $element) { throw "Missing dashboard control $Id" }
        return $element
    }

    function Invoke-DashboardButton([string]$Id) {
        $element = Find-DashboardControl $Id
        $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        Start-Sleep -Milliseconds 250
    }

    if ($Preview) {
        Add-Type -AssemblyName System.Drawing
        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class Frame {
 [DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr dc,int flags);
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,[Out]int[] coords);
}
"@
        function Save-DashboardFrame([string]$Name) {
            Start-Sleep -Milliseconds 800
            $rect=[int[]]::new(4)
            $h=$dashboard.MainWindowHandle
            [void][Frame]::GetWindowRect($h,$rect)
            $image=[Drawing.Bitmap]::new($rect[2]-$rect[0],$rect[3]-$rect[1])
            $canvas=[Drawing.Graphics]::FromImage($image)
            $dc=$canvas.GetHdc()
            try{[void][Frame]::PrintWindow($h,$dc,2)}finally{$canvas.ReleaseHdc($dc);$canvas.Dispose()}
            $image.Save((Join-Path $workspace ".agentguard\$Name.png"),[Drawing.Imaging.ImageFormat]::Png)
            $image.Dispose()
        }
        Start-Sleep -Seconds 6
        Save-DashboardFrame 'dashboard8'
    }
    Invoke-DashboardButton 'SwitchPlot'
    Invoke-DashboardButton 'SwitchPlot'
    Invoke-DashboardButton 'OptimizeContext'
    if ($Preview) {Save-DashboardFrame 'guardian8'}
    $fixture=Join-Path $env:AGENTGUARD_DATA_ROOT 'HookProject'
    $null=New-Item -ItemType Directory -Path $fixture
    (Find-DashboardControl 'HookFolder').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($fixture)
    Invoke-DashboardButton 'EnableHooks'
    foreach ($sub in '.agents','.codex') { if (!(Test-Path "$fixture\$sub\hooks.json")) {throw 'Failed to configure hooks'} }
    Invoke-DashboardButton 'RemoveHooks'
    foreach ($sub in '.agents','.codex') { if (Test-Path "$fixture\$sub\hooks.json") {throw 'Failed to remove hooks'} }
    Invoke-DashboardButton 'Example'
    Start-Sleep -Milliseconds 600
    if ((Find-DashboardControl 'Comparison').Current.Name -notlike '*tokens saved*') { throw 'Preview missing' }
    $previewText=(Find-DashboardControl 'Optimized').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
    if ($previewText -notlike '*CS1002*' -or ($previewText -split 'Restoring').Count -ge 60) {throw 'Example failed'}
    if (Test-Path -LiteralPath (Join-Path $env:AGENTGUARD_DATA_ROOT 'efficiency.json')) {throw 'Demo was counted'}
    Write-Host 'Verified token comparison, preservation of errors and demo isolation.'
    foreach ($section in 'optimizer','agents','disks','projects','analytics','center','activity','settings','integrations','about') {
        $name = (Find-DashboardControl "Nav_$section").Current.Name
        Invoke-DashboardButton "Nav_$section"
        if ((Find-DashboardControl 'PageTitle').Current.Name -ne $name) {
            throw "Could not navigate to $section."
        }
    }
    Invoke-DashboardButton 'Nav_projects'
    $fixture=Join-Path $env:AGENTGUARD_DATA_ROOT 'fixture'
    $null=[IO.Directory]::CreateDirectory((Join-Path $fixture 'dist'))
    [IO.File]::WriteAllText((Join-Path $fixture 'main.py'),'print(42)')
    [IO.File]::WriteAllText((Join-Path $fixture 'dist\app.js'),'generated source')
    (Find-DashboardControl 'ProjectPath').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($fixture)
    Invoke-DashboardButton 'RunScan'
    Start-Sleep -Milliseconds 500
    $null=Find-DashboardControl 'CopyRules'
    Write-Host 'Verified project scan.'
    Invoke-DashboardButton 'Nav_integrations'
    Invoke-DashboardButton 'RunRule'
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while ((Find-DashboardControl 'Outcome').Current.Name -notlike '*Missing or outdated*') {
        if ($timer.Elapsed.TotalSeconds -gt 8) {throw 'Expected missing project rule.'}
        Start-Sleep -Milliseconds 250
    }
    if (Test-Path -LiteralPath (Join-Path $fixture 'AGENTS.md')) {throw 'Read-only validation changed the project.'}
    Write-Host 'Verified read-only rule check.'
    Invoke-DashboardButton 'Nav_settings'
    Invoke-DashboardButton 'SaveSettings'
    Start-Sleep -Seconds 2
    if (!(Test-Path -LiteralPath (Join-Path $env:AGENTGUARD_DATA_ROOT 'settings.json'))) {throw 'Settings save failed.'}
    if ($daemon.HasExited) {throw 'Daemon stopped on settings reload.'}
    Write-Host 'Verified settings save.'
    Invoke-DashboardButton 'Search'
    $query = Find-DashboardControl 'Query'
    $query.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('Codex')
    Start-Sleep -Milliseconds 250
    $result = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Codex')
    $timer=[Diagnostics.Stopwatch]::StartNew()
    while (!$window.FindFirst([Windows.Automation.TreeScope]::Descendants, $result)) {
        if ($timer.Elapsed.TotalSeconds -gt 12) {throw 'Search did not return Codex after settings reload.'}
        Start-Sleep -Milliseconds 250
    }
    Invoke-DashboardButton 'Nav_home'
    Write-Host 'Verified English navigation and search.'

    $duplicateDaemon = Start-Application $daemonPath -ConsoleApp
    if (!$duplicateDaemon.WaitForExit(7000) -or $duplicateDaemon.ExitCode -ne 2) {
        throw 'A duplicate daemon did not exit with the single-instance result.'
    }
    $duplicateUi = Start-Application $uiPath
    if (!$duplicateUi.WaitForExit(7000) -or $duplicateUi.ExitCode -ne 0) {
        throw 'A duplicate dashboard did not exit.'
    }

    if (!$dashboard.CloseMainWindow()) {throw 'Could not close the dashboard.'}
    Start-Sleep -Milliseconds 900
    $dashboard.Refresh()
    if ($dashboard.HasExited -or $dashboard.MainWindowHandle -ne [IntPtr]::Zero -or $daemon.HasExited) {
        throw 'The dashboard did not minimize to the tray.'
    }
    Write-Host 'Verified close to tray.'
    $restore = Start-Application $uiPath
    if (!$restore.WaitForExit(7000)) {throw 'Restore helper timed out.'}
    Write-Host 'Verifying restore from tray by relaunch.'
    Wait-DashboardState $dashboard 'Connected' $daemon.Id

    # Simulate the failure of the disposable daemon started by this test.
    $daemon.Kill()
    if (!$daemon.WaitForExit(7000)) { throw 'The test daemon did not stop.' }
    Wait-DashboardState $dashboard 'Disconnected'
    $daemon = Start-Application $daemonPath -ConsoleApp
    if ($daemon.WaitForExit(350)) { throw $daemon.StandardError.ReadToEnd() }
    Wait-DashboardState $dashboard 'Connected' $daemon.Id
    Write-Host 'Dashboard smoke test passed.'
}
finally {
    foreach ($process in $owned) {
        if (!$process.HasExited) {
            if (!$process.CloseMainWindow() -or !$process.WaitForExit(2000)) {
                $process.Kill()
                $null = $process.WaitForExit(5000)
            }
        }
        $process.Dispose()
    }
}
