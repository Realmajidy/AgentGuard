# AgentGuard 2.0 · AI Agent Performance & Token Guardian

Launch `Installed\AgentGuard-2.0.1\Launch.cmd`. AgentGuard runs locally in English. The launcher opens the Dashboard. About opens optional setup. Select Tokens on the illustration to see recorded days in the last week.

## Automatic filtering

Open Token Guardian, select a trusted project on any canonical local drive and choose Enable or repair. AgentGuard adds its own entries to `.codex/hooks.json` and `.agents/hooks.json`; unrelated entries in an existing JSON file are preserved. Files that are not valid JSON or contain a conflicting non-AgentGuard value are never modified. User-level hooks for `~/.codex/hooks.json` and `~/.gemini/config/hooks.json` can be enabled or removed from the same page. A configured hook still needs client approval. Review the exact command in [Codex Settings > Hooks](https://developers.openai.com/codex/hooks) or `/hooks` and trust the workspace in [Google Antigravity](https://antigravity.google/docs/hooks/). Reopen the project if needed. Antigravity App 2.38+ supports output replacement. Neither client needs a running dashboard for these commands.

Codex Bash results use a PreToolUse command rewrite for single literal `.log` reads (the hook does not grant permission approval) and PostToolUse feedback with continue set to false. The client can describe this as a stopped hook. Antigravity `run_command` and `command_status` use `overwriteResult`. Both paths operate after execution and leave command permissions and policy to the client. No clipboard access is needed. Tool result text can contain untrusted content. Review unexpected diagnostics before acting. Conversation messages, source edits and pre-existing history are outside this filter. An empty `filter-log` stdin reports a non-zero exit status so a failed upstream read is not reported as success.

The input envelope is limited to 4 MiB. Output text must fit 1 MiB and contain recognizable logs. Filtering uses the saved profile and requires at least 256 bytes of potential savings. The automatic path leaves unrecognized output alone for every profile, including Aggressive and Custom; only the CLI and Playground treat Custom or Aggressive plain text as a log. Malformed or unsupported events return an empty JSON object. The statistics ledger stores aggregate normalized byte counts and timestamps when recording is enabled. It counts emitted replacements across projects. Client acceptance and provider billing cannot be inferred. Dashboard totals also include manual and CLI reductions.

Settings can pause optimization, disable recording or authorize specific project paths for idle repair every five minutes. Disable repair for a project before using Remove hooks. Only AgentGuard entries are removed. A CLI alternative is `ag.cmd hooks status "C:\Projects\Example"` with status, enable or disable. Remove hooks before uninstalling the app.

## Optional comparison

Open Token Guardian and choose Try example. This input is labeled by its example prefix and excluded from analytics. Clear it and paste a real terminal or build log. Use Optimize context to compare both panes, inspect diagnostics, then copy the result. The preview is never sent to a provider. Copy writes to the Windows clipboard, which is subject to your system clipboard history and sync preferences. Avoid pasting secrets.

The Playground handles up to 1 MiB of UTF-8 input after normalizing editor line endings to LF. Conservative keeps 500 ordinary lines including 60 final lines. Balanced keeps 200 including 30. Aggressive treats plain text as a log and keeps 60 including 6. Custom allows a limit and protected tail; its default protected tail is `min(30, lines / 2)` and matches the CLI. All filters can preserve more lines to retain diagnostics. Code and JSON heuristics can bypass the filter. Inspect results before use. Diagnostic extraction displays up to 100 matching lines. Copying an unchanged comparison repeatedly in the same editor counts once, and a copy with no byte savings is not recorded. Preview runs are excluded.

## CLI and measurement

From the installed version directory use the provided wrapper with a trusted command:

```powershell
Get-Content .\build.log | .\ag.cmd sanitize --summary
.\ag.cmd run -- dotnet --info
```

The wrapper uses the sibling data root of the installed version. The selected default profile applies to future CLI calls. Record context reduction in Settings controls retention. Per-run context text stays out of the ledger. The dashboard reads aggregate statistics, daily local dates for the last 30 days and a bounded activity journal. Prior undated totals are never attributed to a day. Click a date bar for its precise input, output and number of runs. Empty dates have no recorded events.

Input and output are measured UTF-8 bytes. Reduction is (input minus output) divided by input. Token estimates use four bytes per token. Cost is a hypothetical avoided input charge at the price in Settings per million tokens. A copied result may never be submitted. AgentGuard has no access to provider billing, hidden prompts, model tokenizer decisions or unwrapped terminal traffic.

## Projects and agent resources

Scan project accepts an absolute local directory. It estimates text volume from recognized file extensions, omitting sensitive filenames and links. Metadata scanning is capped at 15,000 entries and ten nested levels. The optional project-root `.agentguard.json` policy is honored by scanning and recommendations; unknown keys are ignored. Generated outputs, logs and large locks are review candidates. The `.git` directory is recommended for exclusion without enumerating its contents. Optional duplicate checking reads at most 8 MiB of same-size candidates up to 1 MiB each. Suggestions are advisory and assume every recognized text file would otherwise be included. Copy context rules produces a review list. Integrations operates on separate built-in managed rule blocks with explicit confirmation. No project analysis is counted as realized savings.

CPU is the measured change in user and kernel time divided by elapsed time and logical processor count. The first reading requires a second sample. RAM is the sum of available working sets, including shared pages. Process counters include non-disk I/O. Oldest process age uses Windows process creation time. Inspector totals only cover the visible process subset. Inspect storage reads metadata on demand for up to 3,000 entries in known profile paths. It counts cache and log files plus recognized databases, without opening the databases. A zero means no matching entries observed in scope. Use Integrations to validate the selected project's rules.

## Version isolation

Version 2.0 uses a v6 named pipe, its own instance leases and `Installed\data-v6`. The old application is left in place. Settings, backup receipts and approval lists are not automatically imported. Two active versions can duplicate sampling. Exit the earlier dashboard and stop its daemon when you are ready to retire the older version. Keep old operation receipts and backups. Never approve the same recurring maintenance tasks in two versions.
