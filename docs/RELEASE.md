# AgentGuard 2.0.1 for Windows 11 x64

See [the product guide](PRODUCT.md) for Token Guardian, profile controls, cost estimation, hook management, agent inspection and reporting.

## Setup and launch

Keep the three release files together. Run Setup.cmd as the current user. Setup verifies the embedded archive digest and extracts a new version into `<workspace>\Installed` beside the release folder. This is an unsigned local build. Its digest detects accidental changes to the archive and cannot authenticate a replaced installer. Use only a trusted local build.

Run Launch.cmd inside the version directory. The launcher derives the component directory from its drive (falling back to `Component\dotnet` or an existing `DOTNET_ROOT`) and shares the sibling `Installed\data-v6` folder between the two executables. It starts the daemon when disconnected. Ensure the old daemon is stopped before switching versions. Development builds may have separate data. Keep their settings and receipts with their original data folder. Any canonical local fixed drive is supported; nothing requires the G drive.

The unpackaged build includes the Windows App SDK files and depends on a local x64 .NET 10 runtime. MSIX would require deployment registration, Windows-managed paths and a signing or trust workflow. The portable deployment avoids those dependencies and updates manually side by side. There is no system startup entry, service, registry update or forced privilege elevation. Starting with Windows is disabled under the local-only requirement. Windows itself controls its own OS caches.

## Dashboard

- Home shows rate, process totals, drive cards and the reason a manual optimization may be unavailable. The chart begins after two valid rates. Optimize now confirms the selected file list before invoking the guarded maintenance commands.
- Disk health displays WD ATA and NVMe counters. The migration panel accepts the original Antigravity conversations directory and a new NTFS destination on a local drive. Keep the receipt and use rollback if needed.
- Projects and plugins uses the selected project or a manually entered local path. Validate checks the bundled rule content. Update and repair reapply the same versioned block. A modified block can require manual review. Restore accepts an existing operation receipt. Agent versions come from discovery. Profile roots on local drives are available for changes.
- Activity filters the local journal by date, category, severity and text. Save writes filtered JSON into the active data directory. Clearing removes the two dashboard history segments after confirmation. It leaves recovery receipts and backups intact.
- Token Guardian manages project and user hooks. Existing unrelated hook entries are preserved; invalid JSON or conflicting AgentGuard entries are left untouched and reported. Each client must approve the generated command. The tooltip and status text report Configured, Off, Outdated, Custom file preserved or Removed.
- Settings groups appearance, monitoring, optimization, backups, token filtering and approved paths. Save reloads sampling while session counters continue. Confirmation prompts appear only when the approved path lists change. Optional settings backup does not turn off mandatory recovery copies for destructive jobs. Retention and size limits apply to approved log candidates. The activity journal rotates separately at 512 KiB. The interface is English only. Ctrl+K opens search and Escape returns home.
- Close hides the window if the native tray icon is available. Right-click it for Open AgentGuard, Automation, Monitoring, Optimization, Settings and Exit dashboard. Exit leaves the independent daemon running. Turning off monitoring suspends sampling. Tray notices depend on Windows settings and the open dashboard.

## Manual safety review

The IPC server only accepts status and liveness operations. The dashboard passes arguments individually to the local executable without a command shell. Scheduled work is opt-in. The existing maintenance scope validates canonical local paths, rejects reparse points, checks for active agents and takes a writer lock. A monitoring pause cancels ongoing scheduled work at safe boundaries. Rule changes, migration and restoration require review dialogs. Never remove backups while recovery is pending. Protect the data directory as part of the current user's trusted environment. Activity exports can contain local paths and process names.

The installer does not overwrite existing versions. Close the processes before removing a version directory. Retain the sibling data directory until all pending operations have been reviewed. Do not remove migrated destinations while junctions reference them.
