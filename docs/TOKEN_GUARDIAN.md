# Token Guardian

The published AgentGuard daemon also provides local command-line tools. Supplying a command runs just that command. Running the executable without arguments starts the monitoring daemon. A live daemon is optional for filtering and handoffs.

## Run on this workspace

Use PowerShell 7 from the project root. These environment variables apply to this shell and its children. Use the same data root for each command if you choose to override the default data directory next to the executable.

```powershell
$env:DOTNET_ROOT_X64 = 'C:\Program Files\dotnet' # or your local .NET 10 x64 SDK directory
$env:TEMP = [IO.Path]::GetTempPath()
$env:TMP = $env:TEMP
$guard = Join-Path $PWD 'src\AgentGuard.Daemon\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\publish\AgentGuard.Daemon.exe'

@('PASS first', 'PASS second', 'warning review', 'Total 2') | & $guard sanitize --tail 1 --summary
& $guard run --lines 80 --tail 15 -- git --no-optional-locks status --short
& $guard /efficiency-report
```

Use `run` for noninteractive native executables. Supply the executable and arguments individually after `--`. The wrapper starts it directly and drains stdout and stderr independently. Its exit code is the child's exit code. The child retains its normal permissions and decides where it writes. Use only commands you would run directly. Cancellation stops the direct child. The tool does not launch a shell or accept commands over IPC.

## Filtering

- Default detection looks for build, test and progress output. Use `--log` for known text logs that lack these markers. Use `--raw` for source files, machine-readable formats or arbitrary data requiring exact byte preservation. Automatic detection is heuristic.
- Output is UTF-8. Invalid UTF-8, NUL-containing streams, recognized structured input, lines over 65536 characters and streams over 8 MiB or 300000 line separators pass through unchanged. This design buffers up to 8 MiB per stream before deciding whether to bypass. A caller's text pipeline can transform binary bytes before the tool receives them.
- Filtering removes recognized ANSI escapes, overwritten progress frames and standalone spinners. It collapses adjacent passing records and repeated lines, retaining the first representative. The ordinary line budget defaults to 200. The reserved tail defaults to the smaller of 30 lines or half the budget. Diagnostics, stack traces and summaries can exceed this budget.
- `--lines N` accepts 1 through 100000. `--tail N` accepts zero through the line budget. Use `--summary` to append byte and line counters to stderr. Use `--no-stats` to avoid writing counters. The rendered summary is outside the measured stream.
- Only streams explicitly sent through this tool contribute to the filter counts. It cannot observe an agent's private model requests.
- Saved profile resolution is shared by the CLI, Playground and automatic hooks through `Optimizer.FromSettings`: omitted profile means Balanced when `tokenLines` is 200, otherwise Custom. Custom uses `min(30, lines / 2)` as its default tail when `tokenTail` is omitted. Automatic hooks always require recognizable log output even for Aggressive or Custom.

## Project preferences

```powershell
& $guard recommend $PWD.Path 'src/AgentGuard.Daemon/Program.cs' 'dist/app.min.js' 'yarn.lock'
```

Recommendations inspect explicit relative paths and file sizes. They never deny reads or edit ignore files. The optional project-root file `.agentguard.json` accepts the following keys. Omitted keys inherit defaults. Arrays replace the corresponding defaults. Include paths take precedence. Unknown keys are ignored. Project scanning (`ContextScan`) uses the same file.

```json
{
  "include": ["build/required-input.cs"],
  "largeLockBytes": 65536,
  "skipDirectories": ["node_modules", "dist", "build", "bin", "obj", ".cache", "tmp"],
  "skipSuffixes": [".min.js", ".min.css", ".map", ".bundle.js", ".tmp"]
}
```

## Handoff and efficiency skills

The installer places both SKILL.md files in the chosen project's .agents/skills directory. It refuses to overwrite different content and moves unchanged copies to a backup on removal. Validate after installation. Review the saved absolute tool path if you relocate the release.

```powershell
& $guard skills $PWD.Path install --apply
& $guard skills $PWD.Path validate
```

In a fresh session use `/handoff` or `/efficiency-report` in Antigravity where supported. In Codex invoke `$handoff` or `$efficiency-report`. Remove the project skills with `& $guard skills $PWD.Path uninstall --apply`. The skills request verified Git evidence where available. The formatter only uses supplied fields. Unknown facts appear as Unverified. It rejects overlong sections to preserve the next action.

```powershell
@{
  goal = 'Check a local build'
  completed = 'Inspected the project tree'
  modifiedFiles = $null
  decisions = 'Use the local SDK'
  knownIssues = $null
  nextAction = 'Run the offline build'
} | ConvertTo-Json -Compress | & $guard /handoff
```

Each recorded invocation updates a small aggregate efficiency.json through an exclusive writer lock, same-directory replacement and a `.bak` copy. It stores counts only. Invalid counters are preserved and reported; unknown fields are ignored. The report shows observed byte changes and estimates context reduction at four bytes per token, rounded down. Language, tokenizer and model affect this approximation. Actual billing data is unavailable. The live portion covers the current daemon lifetime and is independent of historical filter totals.

[Antigravity skills](https://antigravity.google/docs/skills/) · [Codex skills](https://developers.openai.com/codex/skills/)
