# AgentGuard 2.0.1

UserHooks.ps1 status checks both user profiles. Enable installs matching hooks once for all projects. Disable removes only exact matches. The dashboard Token Guardian page can enable or remove the same user-level hooks and also merges into existing files. Codex requires review of each new command definition. Do not combine user and project hooks for the same client. Windows log reads with a single literal .log path can be shortened before Codex receives stdout. Antigravity also filters numbered log reads. Repeated informational lines can be removed while original diagnostic line numbers remain intact.

Open Token Guardian and choose a trusted project on a local drive. Enable or repair adds AgentGuard entries to .codex/hooks.json and .agents/hooks.json; unrelated existing entries are preserved and invalid files are never modified. Review the exact command in Codex Settings > Hooks or /hooks and trust the workspace in Antigravity. Reopen the session if needed. Configured means AgentGuard's entries match. Analytics counts responses issued by local filters across projects. Client acceptance and provider billing are separate.

Inputs over 1 MiB, small or unrecognized output and structured data pass through. The filter keeps diagnostics and the final lines. Pause automatic optimization in Settings to suspend filtering. Optional idle repair only applies to folders explicitly listed under Settings > Folders and permissions. Remove those entries before removing hooks. Remove hooks before uninstalling. Files that are invalid JSON or contain conflicting non-AgentGuard values are preserved.

CLI usage is `ag.cmd hooks enable "C:\Projects\Example"`. Replace enable with status or disable to inspect or undo.

Open Launch.cmd under the normal Windows account. The launcher derives the component directory from its drive, uses an available x64 .NET 10 runtime and starts monitoring if disconnected. Exit the dashboard from the notification area. The daemon is independent. Settings, receipts, backups and history remain in the sibling data-v6 folder across upgrades. Do not mix daemon and UI versions. Exit both processes before switching versions.

The installer verifies the archive, extracts into a new directory beside the release folder and refuses to overwrite an existing version. It does not register services, modify the registry or install a startup task. To uninstall, close both processes and remove only the version directory. Keep data and recovery receipts until any junctions and managed files have been restored. Do not discard backups on uninstall.

Run ag.cmd sanitize --summary with standard input or ag.cmd run -- followed by an executable and its arguments. The wrapper shares the dashboard's v6 statistics directory. Preview input stays local. Automatic reductions, copied non-demo results with byte savings and recorded CLI runs contribute to history. Estimated savings are calculated at 4 UTF-8 bytes per token.
