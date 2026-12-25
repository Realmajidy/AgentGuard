$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$drive=Split-Path $root -Qualifier
$component=if ($env:AGENTGUARD_COMPONENT) { $env:AGENTGUARD_COMPONENT } else { Join-Path $drive 'Component' }
$temp=Join-Path $component 'temp'
if (Test-Path -LiteralPath $temp) { $env:TEMP=$temp; $env:TMP=$temp }
$dotnet=Join-Path $component 'dotnet\dotnet.exe'
if (!(Test-Path -LiteralPath $dotnet) -and !(Get-Command dotnet.exe -ErrorAction SilentlyContinue)) {
    throw 'A .NET 10 x64 runtime is required. Set AGENTGUARD_COMPONENT or install dotnet.'
}
$archive=Join-Path $PSScriptRoot 'AgentGuard-2.0.1-x64.zip'
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne 'EXPECTED_HASH') {throw 'Package checksum mismatch.'}
$ancestors=@()
for ($cursor=$root; $cursor; $cursor=Split-Path -Parent $cursor) {
    $ancestors+=$cursor
    if ((Split-Path -Parent $cursor) -eq $cursor) { break }
}
foreach ($path in @($ancestors)+@("$root\Installed","$root\Installed\data-v6")) {
    if ((Test-Path -LiteralPath $path) -and ((Get-Item -Force -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Installation links are unsupported.'
    }
}
$parent=Join-Path $root 'Installed'
$null=[IO.Directory]::CreateDirectory($parent)
$target=Join-Path $parent 'AgentGuard-2.0.1'
if (Test-Path -LiteralPath $target) {throw "Already installed in $target. Existing files were kept."}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stage=Join-Path $parent ('setup-'+[guid]::NewGuid().ToString('N'))
[IO.Compression.ZipFile]::ExtractToDirectory($archive,$stage)
foreach ($file in 'src\AgentGuard.UI\AgentGuard.UI.exe','src\AgentGuard.Daemon\AgentGuard.Daemon.exe','src\AgentGuard.UI\Art\Watch.svg','Launch.cmd') {
    if (!(Test-Path -LiteralPath (Join-Path $stage $file) -PathType Leaf)) {throw "Missing file $file"}
}
[IO.Directory]::Move($stage,$target)
Write-Host "Installed. Start $target\Launch.cmd"
