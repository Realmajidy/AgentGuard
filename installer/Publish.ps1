$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$drive=Split-Path $root -Qualifier
$component=if ($env:AGENTGUARD_COMPONENT) { $env:AGENTGUARD_COMPONENT } else { Join-Path $drive 'Component' }
$temp=Join-Path $component 'temp'
if (Test-Path -LiteralPath $temp) { $env:TEMP=$temp; $env:TMP=$temp }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$release=Join-Path $root 'release'
$null=[IO.Directory]::CreateDirectory($release)
if ((Get-Item -LiteralPath $release).Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected link'}
$archive=Join-Path $release 'AgentGuard-2.0.1-x64.zip'
$tmp=$archive+'.'+[guid]::NewGuid().ToString('N')
$zip=[IO.Compression.ZipFile]::Open($tmp,'Create')
try {
    foreach ($project in 'AgentGuard.Daemon','AgentGuard.UI') {
        $base=Join-Path $root "src\$project\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\publish"
        if (!(Test-Path -LiteralPath (Join-Path $base "$project.exe"))) {throw "Publish $project first"}
        $queue=[Collections.Generic.Queue[string]]::new()
        $queue.Enqueue($base)
        while ($queue.Count) {
            foreach ($item in Get-ChildItem -LiteralPath $queue.Dequeue()) {
                if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {throw 'Unexpected link'}
                if ($item.PSIsContainer) {
                    if ($item.Name -notin 'data','logs','backups','state','operations','quarantine','Fonts') {$queue.Enqueue($item.FullName)}
                    continue
                }
                if ($item.Extension -in '.pdb','.log','.jsonl','.db','.sqlite','.bak','.tmp' -or $item.Name -eq 'settings.json') {continue}
                $name="src/$project/"+$item.FullName.Substring($base.Length+1).Replace('\','/')
                $null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$item.FullName,$name,'Fastest')
            }
        }
    }
    foreach ($file in 'Launch.cmd','ag.cmd','README.md','UserHooks.ps1') {
        $null=[IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PSScriptRoot $file),$file)
    }
} finally {$zip.Dispose()}
if (Test-Path -LiteralPath $archive) { [IO.File]::Delete($archive) }
[IO.File]::Move($tmp,$archive)
$hash=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash
$template=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Install.ps1'))
[IO.File]::WriteAllText((Join-Path $release 'Install.ps1'),$template.Replace('EXPECTED_HASH',$hash))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Setup.cmd') -Destination $release
foreach ($file in 'Launch.cmd','ag.cmd','README.md') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $release -Force
}
Write-Host "$archive $hash"
