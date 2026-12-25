param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$Offline,
    [switch]$Publish
)

$ErrorActionPreference = 'Stop'
$drive = Split-Path $PSScriptRoot -Qualifier
$component = if ($env:AGENTGUARD_COMPONENT) { $env:AGENTGUARD_COMPONENT } else { Join-Path $drive 'Component' }
$dotnetRoot = if ($env:AGENTGUARD_DOTNET_ROOT) { $env:AGENTGUARD_DOTNET_ROOT } else { Join-Path $component 'dotnet' }
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet)) {
    $found = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($null -eq $found) { throw "dotnet.exe not found. Set AGENTGUARD_DOTNET_ROOT or AGENTGUARD_COMPONENT." }
    $dotnet = $found.Source
    $dotnetRoot = Split-Path -Parent $dotnet
}
$dotnetHome = Join-Path $component 'dotnet-home'
$tempRoot = Join-Path $component 'temp'
$environment = @{
    DOTNET_ROOT = $dotnetRoot
    DOTNET_ROOT_X64 = $dotnetRoot
    DOTNET_CLI_HOME = $dotnetHome
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    DOTNET_NOLOGO = '1'
    APPDATA = $dotnetHome
    LOCALAPPDATA = $dotnetHome
    NUGET_PACKAGES = Join-Path $component 'nuget\packages'
    NUGET_HTTP_CACHE_PATH = Join-Path $component 'nuget\http-cache'
    NUGET_PLUGINS_CACHE_PATH = Join-Path $component 'nuget\plugins-cache'
    NUGET_SCRATCH = Join-Path $tempRoot 'nuget-scratch'
    TEMP = $tempRoot
    TMP = $tempRoot
    PATH = "$dotnetRoot;$env:PATH"
}

$originalValues = @{}
Push-Location -LiteralPath $PSScriptRoot
try {
    foreach ($entry in $environment.GetEnumerator()) {
        $originalValues[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key, 'Process')
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }

    $restoreOptions = @()
    if ($Offline) {
        $localFeed = Join-Path $component 'nuget\local-feed'
        $restoreOptions = @('--source', $localFeed, '-p:NuGetAudit=false')
    }

    & $dotnet restore AgentGuard.sln --configfile nuget.config --disable-build-servers -p:Platform=x64 -v minimal @restoreOptions
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    & $dotnet build AgentGuard.sln -c $Configuration --no-restore --disable-build-servers -p:Platform=x64 -v minimal
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    & $dotnet test AgentGuard.sln -c $Configuration --no-build --disable-build-servers -p:Platform=x64 -v minimal
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    if ($Publish) {
        foreach ($app in 'AgentGuard.Daemon', 'AgentGuard.UI') {
            & $dotnet publish "src/$app/$app.csproj" -c $Configuration -p:Platform=x64 --no-restore --disable-build-servers -v minimal
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
    }
    exit 0
}
finally {
    foreach ($entry in $originalValues.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }
    Pop-Location
}
