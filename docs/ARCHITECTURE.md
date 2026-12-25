# Architecture

The sampling worker advances Core's AgentLifecycle from monotonic timestamps. The daemon's Automation coordinator owns one cancellable task and the per-session journal. FileSystemWatcher callbacks only signal changes. A separate worker builds bounded project snapshots. All consumers use the local status pipe. See [autonomous monitoring](AUTOMATION.md) for scheduling and recovery behavior.

| Project | Foundation responsibility |
|---|---|
| AgentGuard.UI | WinUI 3 shell, independently scoped instance lease, cancellable dashboard status polling |
| AgentGuard.Daemon | Standalone process, instance lease, dependency composition, settings load, lifecycle log and status endpoint |
| AgentGuard.Core | Settings data, local path policy, filter profiles and domain validation |
| AgentGuard.Contracts | Versioned IPC request, response and status types |
| AgentGuard.Infrastructure | Windows instance leases, named pipe transport, settings persistence, hook file management and rotating lifecycle log |
| AgentGuard.Integrations | Local discovery and path matching for Codex and Antigravity |

The daemon and UI reference Infrastructure. Infrastructure references Contracts and Core. The daemon composes the settings store, clock, logger and pipe server at startup. The UI constructs its own pipe client. Core and Contracts have no WinUI dependency.

Each process acquires a different named handle restricted to its Windows user and Terminal Services session. Closing the dashboard cancels its polling task. The daemon keeps serving until stopped independently. Both instance handles are released by Windows on process exit.

The daemon waits asynchronously for a pipe connection while two workers publish process and disk snapshots. Core calculates rates and alerts. Infrastructure owns Windows process handles, WMI queries and the shared runtime path resolver. `DaemonHost` keeps the process monitor, session start timestamp and disk history for the daemon lifetime: reloading `settings.json` rebuilds the cycle with the new settings while session counters continue. Each background worker is isolated; an unexpected worker failure is logged and the cycle is rebuilt instead of terminating the daemon. The UI reconnects on its next polling interval. Startup is manual.
