# Changelog

## 2.0.1

- Hook management now merges AgentGuard entries into existing Codex and Antigravity hook files, preserves unrelated entries and supports user-level profiles from the dashboard in addition to the project scope.
- Codex PreToolUse only rewrites the command text and no longer returns an explicit permission allow decision. Generated commands quote canonical paths and resolve `dotnet.exe` from configuration or PATH instead of a fixed drive.
- PATH policy accepts any canonical local fixed-drive path while still rejecting UNC paths, reparse points, relative segments, alternate data streams and trailing dots or spaces.
- Settings and efficiency ledgers ignore unknown JSON members so forward fields or manual annotations do not suspend automation or stop recording. The ledger now flushes to disk, keeps a `.bak` copy and validates per-client usage counters.
- Automatic filtering and CLI/Playground now resolve profiles, line budgets and tails through one shared `Optimizer.FromSettings` mapping. Automatic hooks always require recognizable log output.
- Daemon reliability: background workers are isolated and rebuilt after unexpected failures, storage polling and lifecycle updates are guarded, session counters, alerts and disk history survive settings reloads, and a busy maintenance lease no longer suspends automation permanently.
- Hook robustness: malformed payloads fail open with an empty object instead of throwing, and empty `filter-log` input returns a non-zero status so a failed upstream read is not reported as success.
- Project scanning honors `.agentguard.json`, uses case-insensitive skip matching and a narrower sensitive-file heuristic. Project watcher and junction protected-name checks no longer reject ordinary names such as `tokenizer.cs` or `author.cs`.
- UI fixes: tray label matches the Automation destination, settings confirmations appear only when lists actually change, About uses the assembly version, Playground skips recording zero-saving copies, and polling/tray/close paths guard against unexpected exceptions.
- Installer and build scripts derive paths from their own drive, with `AGENTGUARD_COMPONENT`, `AGENTGUARD_DOTNET_ROOT` and `AGENTGUARD_DOTNET` overrides. Documentation refreshed for 2.0.1 and the v6 namespace.
- Added tests for malformed hooks, pipe exit behavior, hook merging, unknown settings/ledger fields, shared filter options, project policy scanning and local-drive path policy (98 tests total).

## 2.0.0

- Added automatic pre-tool filtering for Codex literal `.log` reads and numbered log condensation for Antigravity `read_file`.
- Added project and user hook installation, idle hook repair and the live usage measurements documented in `LIVE_USAGE.md`.
- Added the v6 pipe, lease and `Installed\data-v6` namespace so 2.0 can run beside earlier versions.
- Applied the updated 251-line condensation behavior and live hook statistics.

## 1.2.0 Token Optimizer

- Replaced the bilingual home screen with an English workflow for comparing context and reviewing real local measurements.
- Added an interactive Playground, four profiles, dated analytics, bounded project review and onboarding.
- Added CPU, memory, process uptime and on-demand storage inspection, with version 5 IPC and separate local data.

## 1.1.0 Windows dashboard

- Added an illustrated bilingual dashboard, native tray, health tiles, plugin controls, activity filters and grouped settings with live daemon reload.
- Added read-only Windows ATA SMART retrieval, lifetime counters for WD drives, physical disk activity samples and version 4 IPC.
- Added an unpackaged x64 installer with SHA-256 verification and a G-only launcher.

## 1.0.0 Autonomous daemon

- Added lifecycle scheduling with a configurable exit delay, cancellation and explicit file allowlists.
- Added read-only project discovery, durable session recovery and interruption review.
- Added the bilingual Automation page, dashboard warnings and version 3 status responses.
- Read NVMe health logs through a query-only device handle when supported.

## 1.0.0 Token Guardian

- Added the sanitize and run commands, separate stream processing and a local aggregate ledger.
- Added advisory project policies, six-section handoff formatting, shared project skills and live efficiency reporting.

## 1.0.0 manual maintenance

- Added G drive SQLite checks, separate checkpoint and compaction operations, verified recovery copies and log quarantine.
- Added NTFS junction migration with a retained original, rollback and operation receipts.
- Added project and profile rule assets, safe marker editing and conflict-aware restoration.

## 1.0.0 monitoring

- Added read-only agent discovery, process counter deltas, sustained alerts and Windows storage inventory with limited-permission fallback.
- Upgraded the named pipe to version 2 and extended the dashboard smoke test to inspect live metrics.

## 1.0.0 foundation

- Audited the Windows and G drive toolchain and pinned compatible package versions.
- Added the independent daemon, the live WinUI status shell, and per-user/session instance leases.
- Added versioned local IPC, settings recovery, bounded lifecycle logging and automated foundation tests.
