# Testing guide

## 2.0.1 verification

Offline x64 Release build completes with zero warnings and errors. 98 automated tests pass: Core 21, Infrastructure 6, Integration 9 and Safety 62. New coverage includes malformed hook payloads, hook-file merging and user profiles, pipe empty-input exit status, unknown settings and ledger members, ledger backup and per-client counter validation, shared filter-option mapping, project policy scanning and local-drive path policy.

```powershell
.\build.ps1 -Offline -Configuration Release
```

`build.ps1` locates the SDK and component cache from the repository drive or from `AGENTGUARD_COMPONENT` / `AGENTGUARD_DOTNET_ROOT`; no drive letter is hard-coded. Tests use disposable fixtures beside the test binaries and accept only local fixed-drive paths, so they can run on any local drive. The manual smoke scripts (`Test-DashboardConnection.ps1`, `Test-Automation.ps1`, `Test-Codex.mjs`, `Test-Antigravity.mjs`) remain development-machine helpers with their original drive assumptions.

The previous phase notes below are historical; counts and component versions refer to the release that introduced them.

## Phase 7 verification

AgentGuard 1.2.0 x64 published offline with zero warnings and errors. All 75 tests passed. New coverage includes four profiles, ANSI removal, Windows editor line endings, diagnostic preservation, price and profile validation, bounded duplicate detection, CPU baselines and undated legacy ledger migration.

The English WinUI smoke test checked onboarding, the comparison example, exclusion of the example from analytics, project discovery in a fixture, read-only rule validation, search after settings reload, tray close and restore, and reconnect. The v5 monitoring test read both physical drives, recovered from forced interruption without replay, and suspended and resumed. The sampled working set was 47.5 MiB. This is a point measurement, not a long-term resource benchmark.

Verified installed assemblies against published files. With an isolated test directory, the installed CLI reduced a repeated build fixture from 2940 to 881 bytes, retained its diagnostic and recorded exactly one daily run. The installed UI launched the matching daemon, displayed that daily reduction, previewed a separate example and scanned the Core project. These measurements do not represent provider billing or user history.

## Phase 6 verification

Release 1.1.0 built offline with no warnings or errors. 66 tests passed including WD ATA checksum, missing fields, unknown models, failure prediction, timeline persistence, clearing and settings validation. The live test read both the SATA HDD and NVMe SSD through the version 4 pipe, detected project removal, checked recovery and suspended and resumed monitoring through settings reload. The WinUI smoke test verified monitoring, navigation, settings save, language switching, search, close to tray, relaunch and reconnect. The daemon working set in that sample was 47.2 MiB.

Installed the verified package on G, compared the two installed assemblies with the published builds, then launched the installed dashboard with --monitor using an isolated data root. The matching installed daemon started. Checked the dashboard, disks and settings in Persian. The validation did not change actual agent instructions or migrate user data. High-contrast operation, non-default DPI, other SATA models and long-duration stability remain unverified.

## Phase 5 verification

The offline x64 Release build passed 60 tests with zero warnings and errors. The suite simulates 86400 one-second lifecycle samples, verifies debounce, denied roots, old settings, multiple project roots, native log parsing and a pending operation. Isolated quarantine tests substitute the process activity signal, verify return of an agent blocks work and confirm that only the approved fixture moves. Live agent files were untouched.

The [automation test](AUTOMATION.md) exercised 90 consecutive status polls, marker creation/removal and abrupt process termination with recovery on a second launch. Another 15-poll run checked partial settings. The dashboard smoke test covered navigation including Automation, language, search and reconnection. These are short Windows integration runs and an accelerated lifecycle test. They do not measure overnight memory or power use.

On the test system Windows denied reliability counters. The NVMe health page returned temperature, percentage used, power-on time, host writes, media errors and warning bits. The SATA HDD exposed basic inventory only.

## Phase 4 verification

The offline x64 Release build completed with zero warnings and errors. All 49 tests passed. Coverage includes 100000 passing lines, streams exceeding 8 MiB, invalid UTF-8, structured input, Persian diagnostics, process exit codes, concurrent ledger updates, handoff bounds and skill removal with user changes.

The published dashboard smoke test passed. The CLI smoke test reduced a five-line sample from 68 to 42 bytes while preserving a Persian warning and the final total. The report read a recorded handoff and live daemon data. The process wrapper returned the child's exit code 17. Both project skills validated against the embedded files. Native agent-session invocation remains untested.

## Phase 3 verification

Release x64 built offline with zero warnings and errors after caching Microsoft.Data.Sqlite.Core 10.0.0 and SQLitePCLRaw.provider.winsqlite3 2.1.11. All 34 cases passed, including 14 safety cases. Temporary G drive fixtures exercised SQLite WAL checkpoint, VACUUM and recovery, busy-file refusal, reactivation before directory switch, NTFS junction rollback, rule restoration and log quarantine. The published dashboard smoke test passed. The CLI returned a validation result and blocked a maintenance request while agents were running. No live agent database was used as a fixture.

## Phase 2 verification

The offline Release build and publish succeeded with zero warnings and errors after caching System.Management 10.0.0. All 21 tests passed. The published UI smoke test verified the process summary, agent list, storage report, single-instance behavior and reconnection. The live daemon reported 15 processes and two physical disks. Reliability counters were unavailable on the test account.

With the dashboard closed and both agents active, a 20-second observation after warmup measured 78.125 ms of daemon CPU time and zero additional process transfer bytes. Private bytes were 11.77 MiB and working set was 43.59 MiB around the final status request. A longer idle benchmark without running agents remains outstanding.

The Release build command in [Build guide](BUILD_GUIDE.md) runs all four test projects. Core verifies the x64 test host and settings validation. Infrastructure exercises atomic settings persistence, backup fallback, cancellation and rotation. Integration verifies named pipe restart and instance lease behavior. Safety verifies rejected requests, oversized frames, and the next valid connection.

Run the published-binary smoke test from an interactive Windows session, with other AgentGuard instances closed. It reads the actual dashboard via Windows UI Automation. It checks connection, duplicate launches, independent dashboard close, and reconnection after the daemon process exits.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Test-DashboardConnection.ps1
```

The execution policy option applies only to the test's PowerShell process. The script uses a disposable data directory under `.agentguard` on the repository drive. Hardware sampling, vendor telemetry and long-running performance measurements are outside the foundation test suite.

## Foundation verification

The offline x64 Release restore, build, test and publish commands completed on the audited Windows host. The build had zero warnings and zero errors, and all 12 automated cases passed. The published-binary UI Automation test passed, including duplicate launch checks, reopening the dashboard against the same daemon PID and reconnecting to a new PID after a daemon exit. One connected-daemon snapshot reported 30.9 MiB working set and 7.7 MiB private bytes. This is a startup observation, not an idle memory benchmark.
