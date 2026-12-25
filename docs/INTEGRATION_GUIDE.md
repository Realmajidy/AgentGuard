# Manual maintenance

These commands run in a separate invocation of the published daemon executable. Use a private data directory outside the selected source and destination and keep it consistent across sessions. Set the runtime paths as in the build guide. Run the following in PowerShell from the repository root.

```powershell
$env:DOTNET_ROOT = 'C:\Program Files\dotnet' # or your local .NET 10 x64 SDK directory
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:AGENTGUARD_DATA_ROOT = (Join-Path $PWD '.agentguard')
$guard = '.\src\AgentGuard.Daemon\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64\publish\AgentGuard.Daemon.exe'
& $guard receipts
```

Supply existing absolute paths on a local fixed drive using backslashes. The same canonical policy applies on every drive; UNC paths, alternate data streams, relative segments, trailing dots or spaces and reparse points are rejected. Each command with --apply requires the agent processes to be closed. An agent-like process name can conservatively block maintenance across sessions. Run these commands from a separate console. Use only a trusted local NTFS volume and private working directories with no concurrent editors. All changes are manual. The dashboard continues to provide monitoring only.

| Command after `& $guard` | Effect |
|---|---|
| `inspect $conversations` | List database metadata and activity concerns |
| `checkpoint $db --apply` | Verify a backup and request a WAL checkpoint |
| `vacuum $db --apply` | Compact a separately eligible database |
| `recover-db $db $id --apply` | Reconstruct an independent verified copy in the receipt folder |
| `logs $logDirectory` | Preview top-level .log and .txt candidates older than 7 days or larger than 25 decimal MB in a selected log or logs folder |
| `quarantine $logFile --apply` | Recheck and move the specified eligible file into the receipt folder |
| `restore-log $logFile $id --apply` | Return the log to its original path if free |
| `rules $agent $root validate` | Inspect an instruction file |
| `rules $agent $root backup --apply` | Save a copy and record its digest |
| `rules $agent $root install --apply` | Install or update the marked block |
| `rules $agent $root uninstall --apply` | Remove the marked block and retain outside text |
| `rules $agent $root restore $id --apply` | Restore the previous bytes if the current version still matches the receipt |
| `migrate $conversations $newDirectory --apply` | Create and verify a fresh destination on the same or another local NTFS drive and switch the original path to an NTFS junction |
| `rollback $conversations $id --apply` | Restore the pre-migration directory and retain the destination including subsequent changes |

Use the operation ID printed by a command or listed by receipts. Logs and receipts are local. Keep operation folders private because backups can contain instructions or database contents. Exit code 0 indicates command completion. Read the result for eligibility or validation status. Exit codes 1 and 2 indicate a failure or invalid invocation.

## Rules

Choose codex or antigravity as the agent. Codex uses AGENTS.md in an explicitly selected project or CODEX_HOME. An existing AGENTS.override.md blocks installation. Antigravity uses .agents/rules/lean-ops.md in a workspace or config/rules/lean-ops.md in a selected .gemini profile. Confirm the selected profile is the one the agent uses. Both assets are estimated below 150 tokens each. UTF-8 and BOM-marked UTF-16 are supported. A separator newline added to an unterminated original line can remain on uninstall. Use the install receipt to restore exact bytes before further edits.

[Codex instructions](https://developers.openai.com/codex/guides/agents-md/) · [Antigravity rules](https://antigravity.google/docs/rules/)

## Migration and interruption

Select a conversations directory under .gemini/antigravity and a fresh destination with an existing parent on a local NTFS drive. The migration checks file contents and paths with SHA-256. A side-by-side renamed original serves as the backup. The junction identity and target guard rollback. Files whose names look like authentication state, credentials or tokens are rejected from the source; ordinary names such as `author.cs` are allowed. Moving a directory to another physical drive can shift subsequent writes; keep that in mind when choosing the destination.

Use ordinary files without special metadata requirements. The manifest covers named file paths, sizes, contents and empty directories. It does not certify ACL equivalence, alternate streams or other extended metadata. If a copy stops early, keep the source and partial destination. Use receipts to locate the operation, run rollback to verify or restore the original, then review the retained target before choosing a new one. After rollback, changes made in the destination remain there and require reconciliation. A mismatched original backup or junction identity requires manual review.

[SQLite checks and recovery](SQLITE_SAFETY.md) · [Windows reparse points](https://learn.microsoft.com/en-us/windows/win32/fileio/reparse-points)
