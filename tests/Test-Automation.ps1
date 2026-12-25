param([ValidateRange(12,3600)][int]$Seconds = 90)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$drive = Split-Path $root -Qualifier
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
$env:AGENTGUARD_DATA_ROOT = Join-Path $root ('.agentguard\phase5-' + [Guid]::NewGuid().ToString('N'))
$binary = Join-Path $root 'src\AgentGuard.Daemon\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\publish\AgentGuard.Daemon.exe'
$folder = Join-Path $env:AGENTGUARD_DATA_ROOT 'watch'
$marker = Join-Path $folder 'package.json'
$null = [IO.Directory]::CreateDirectory($folder)
[IO.File]::WriteAllText((Join-Path $env:AGENTGUARD_DATA_ROOT 'settings.json'),
    (@{schemaVersion=1;sampleSeconds=1;projectRoots=@($folder)} | ConvertTo-Json))

function Read-AgentGuardStatus($child) {
    $name = "AgentGuard.v6.$([Security.Principal.WindowsIdentity]::GetCurrent().User.Value).$($child.SessionId)"
    $pipe = [IO.Pipes.NamedPipeClientStream]::new('.',$name,[IO.Pipes.PipeDirection]::InOut)
    try {
        $pipe.Connect(3000)
        $reader = [IO.BinaryReader]::new($pipe)
        foreach ($op in 'hello','status') {
            $payload = [Text.Encoding]::UTF8.GetBytes((@{version=5;operation=$op}|ConvertTo-Json -Compress))
            $pipe.Write([BitConverter]::GetBytes($payload.Length),0,4)
            $pipe.Write($payload,0,$payload.Length)
            $size = $reader.ReadInt32()
            if ($size -le 0 -or $size -gt 262144) { throw 'Invalid response length' }
            $response = [Text.Encoding]::UTF8.GetString($reader.ReadBytes($size)) | ConvertFrom-Json
            if ($response.kind -notin 'ok','status') {throw $response.error}
        }
        if ($response.status.processId -ne $child.Id) {throw 'Another daemon owns this session'}
        return $response.status
    } finally { $pipe.Dispose() }
}

foreach ($round in 1,2) {
    $child = Start-Process -FilePath $binary -WindowStyle Hidden -PassThru
    try {
        Start-Sleep -Seconds 3
        $status = Read-AgentGuardStatus $child
        if (!$status.automation -or $status.automation.issue) {throw ($status.automation | ConvertTo-Json)}
        if ($round -eq 2) {
            if (!$status.automation.recovered -or $status.automation.projects.Count) {throw 'Recovery failed'}
            'Recovered without replay'
            $settingsPath=Join-Path $env:AGENTGUARD_DATA_ROOT 'settings.json'
            foreach ($enabled in $false,$true) {
                [IO.File]::WriteAllText($settingsPath,(@{schemaVersion=1;sampleSeconds=1;monitoringEnabled=$enabled}|ConvertTo-Json))
                $matched=$false
                for ($attempt=0;$attempt -lt 12;$attempt++) {
                    Start-Sleep -Milliseconds 500
                    try { $fresh=Read-AgentGuardStatus $child } catch {continue}
                    if (!$fresh.automation) {continue}
                    if (!$enabled -and $fresh.automation.state -eq 'Suspended' -and !$fresh.monitoring) {$matched=$true;break}
                    if ($enabled -and $null -ne $fresh.monitoring.sampled) {$matched=$true;break}
                }
                if (!$matched) {throw "Reload of monitoringEnabled=$enabled failed"}
            }
            'Verified live suspend and resume'
            break
        }
        [IO.File]::WriteAllText($marker,'{}')
        for ($i=1; $i -le $Seconds; $i++) {
            Start-Sleep -Seconds 1
            $status = Read-AgentGuardStatus $child
            if ($status.monitoring.error -or !$status.automation) {throw 'Sampling error'}
            if ($i -eq 6) {
                if ($status.automation.projects -notcontains $folder) {throw 'Discovery failed'}
                Remove-Item -LiteralPath $marker
            }
            if ($i -ge 12 -and $status.automation.projects.Count) {throw 'Removal failed'}
        }
        $status.storage | ConvertTo-Json -Depth 4
        "$Seconds polls, $($status.automation.state), $($child.WorkingSet64) bytes"
    } finally {
        if (!$child.HasExited) { $child.Kill(); $null = $child.WaitForExit(3000) }
        $child.Dispose()
    }
}
