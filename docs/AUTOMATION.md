# Autonomous monitoring

Use the published daemon and dashboard from the same build. Open Automation (پایش خودکار) or search for a project. With no settings, sampling, SMART and rate alerts work, discovery has no roots, and the maintenance queue is empty.

Edit data/settings.json beside AgentGuard.Daemon.exe, or settings.json inside the project's AGENTGUARD_DATA_ROOT. Preserve other settings; unknown fields are ignored on load. The daemon watches this file and starts a fresh sampling cycle on change while keeping session counters, alerts and disk history. Reopen the dashboard after an external edit. Example for monitoring the application source alone:

```json
{
  "schemaVersion": 1,
  "sampleSeconds": 5,
  "exitDebounceSeconds": 5,
  "projectRoots": ["G:\\Project\\Pc\\AgentGuard\\src"],
  "autoCheckpointDatabases": [],
  "autoQuarantineLogs": []
}
```

Use up to eight distinct absolute local-drive paths per list, each at most 240 characters. Omit trailing separators. Never register the volume root. Remove an entry to unregister it. Discovery watches names, coalesces changes for two quiet seconds (ten seconds maximum), and checks for missed changes after ten minutes. Unavailable roots retry after 30 seconds. Errors including buffer overflow recreate watchers and trigger a rescan. Each pass is bounded to 8192 entries per root, depth six and 48 reported projects. Partial results are flagged only when a limit actually truncates the scan. The scanner skips links, generated folders and .git contents. It detects repository or build markers without reading source files.

Only add exact paths to the two automation lists if you authorize recurring changes to those files. Checkpoints use the existing Antigravity conversations policy and backup. Quarantine applies only to eligible files in log or logs directories. See [maintenance and recovery](INTEGRATION_GUIDE.md). No automatic VACUUM, installation, migration or permanent log deletion. Do not list a file in a watched project unless you independently intend to maintain it.

The session begins idle. An observed agent followed by exit starts a monotonic quiet interval. Work starts at the first qualifying sample after expiry. A restart during the interval disarms that exit. Reappearance during work requests cancellation at safe boundaries. Short processes between samples can be missed. Each job rechecks candidate processes across sessions, free space and path safety. A shared exclusive writer handle serializes changes with CLI maintenance. If manual maintenance already owns the lease, the batch reports `MaintenanceBusy` and automation stays armed for the next exit cycle instead of suspending. Individual failures appear in the last results. Access uncertainty or recovered/invalid configuration suspends work. Review unexpected causes before restarting.

The session journal in data/state stores lifecycle transitions, last results and the latest high-write alert. This includes local paths. There is no continuous sample log. After an abrupt stop, launch the daemon again. It reports recovery, rebuilds the project inventory and waits for a new active/exit cycle. No system startup or scheduled task is installed. If operations/auto-pending.json exists, automation is suspended. Stop all daemons sharing the data folder, inspect the marker and receipts, and follow the recovery guide before archiving the marker and restarting. Preserve an unreadable journal for investigation before moving it aside. A conflicting writer or lost storage can require a restart.

Approved hook projects are repaired only while idle and paused optimization is off. Hook repair now adds AgentGuard entries to existing hook files and leaves other entries alone; invalid files are preserved unchanged.

## Verification

Run the offline Release publish and tests from the project root. With the regular daemon stopped, run tests\Test-Automation.ps1 in PowerShell 7. The test uses an isolated .agentguard folder, exercises discovery and removal during repeated IPC connections, prints disk metrics, forcibly ends only its own child and checks recovery on relaunch. The default is 90 seconds. Use -Seconds 1800 for a longer run. Then run tests\Test-DashboardConnection.ps1 in Windows PowerShell to check the native UI and reconnect behavior.
