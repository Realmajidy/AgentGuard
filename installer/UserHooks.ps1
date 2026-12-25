param([ValidateSet('enable','disable','status')][string]$Mode='status')
$ErrorActionPreference='Stop'
$install=$PSScriptRoot
$root=Split-Path -Parent (Split-Path -Parent $install)
$data=if ($env:AGENTGUARD_DATA_ROOT) { $env:AGENTGUARD_DATA_ROOT } else { Join-Path $root 'Installed\data-v6' }
$dll=Join-Path $install 'src\AgentGuard.Daemon\AgentGuard.Daemon.dll'
$drive=Split-Path $root -Qualifier
$dotnet=if ($env:AGENTGUARD_DOTNET) { $env:AGENTGUARD_DOTNET } elseif (Test-Path (Join-Path $drive 'Component\dotnet\dotnet.exe')) { Join-Path $drive 'Component\dotnet\dotnet.exe' } else { (Get-Command dotnet.exe -ErrorAction SilentlyContinue).Source }
if (!$dotnet) { throw 'dotnet.exe was not found. Set AGENTGUARD_DOTNET or install the .NET runtime.' }
$userHome=[Environment]::GetFolderPath('UserProfile')
$locations=[ordered]@{
    codex=Join-Path $userHome '.codex\hooks.json'
    antigravity=Join-Path $userHome '.gemini\config\hooks.json'
}
if ($env:CODEX_HOME -and [IO.Path]::GetFullPath($env:CODEX_HOME) -ne (Split-Path $locations.codex)) {throw 'Unexpected CODEX_HOME'}
if ($Mode -eq 'enable' -and !(Test-Path -LiteralPath $dll -PathType Leaf)) {throw 'Install AgentGuard first'}
$added=@()
try {
    foreach($agent in $locations.Keys) {
        $file=$locations[$agent]
        $cmd="`"$dotnet`" `"$dll`" hook $agent `"$data`""
        $handler=[ordered]@{type='command';command=$cmd;timeout=4}
        if($agent -eq 'codex'){
            $handlers=@([ordered]@{hooks=@($handler);matcher='Bash'})
            $spec=@{hooks=[ordered]@{PreToolUse=$handlers;PostToolUse=$handlers}}
        }else{
            $spec=@{AgentGuard=@{PostToolUse=@([ordered]@{matcher='run_command|command_status|read_file';hooks=@($handler)})}}
        }
        $expected=ConvertTo-Json -InputObject $spec -Depth 10 -Compress
        $parent=Split-Path -Parent $file
        if (!(Test-Path -LiteralPath $parent -PathType Container)) {throw "Missing profile directory $parent"}
        for($item=$file;$item;$item=Split-Path -Parent $item) {
            if((Test-Path -LiteralPath $item) -and ((Get-Item -Force -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Link blocked $item"}
        }
        if(Test-Path -LiteralPath $file){
            if((Get-Item -LiteralPath $file).Length -gt 8192 -or [IO.File]::ReadAllText($file) -cne $expected) {
                Write-Output "$agent custom file preserved"
                continue
            }
            if($Mode -eq 'disable'){
                Remove-Item -LiteralPath $file
                Write-Output "$agent removed"
            }else{ Write-Output "$agent configured" }
        }elseif($Mode -eq 'enable'){
            $bytes=[Text.Encoding]::UTF8.GetBytes($expected)
            $stream=[IO.File]::Open($file,'CreateNew','Write','None')
            try { $stream.Write($bytes,0,$bytes.Length) } finally { $stream.Dispose() }
            $added+=@{Path=$file;Expected=$expected}
            Write-Output "$agent configured"
        }else{ Write-Output "$agent off" }
    }
} catch {
    foreach($entry in $added){
        if([IO.File]::ReadAllText($entry.Path) -ceq $entry.Expected){Remove-Item -LiteralPath $entry.Path}
    }
    throw
}
