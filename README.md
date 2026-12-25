<div align="center">

<img src="assets/hero.png" alt="AgentGuard" width="100%" />

<br />

<p>
  <strong>English</strong> &nbsp;·&nbsp; <a href="README.fa.md"><strong>فارسی</strong></a>
</p>

<p>
  Local AI agent monitor, storage health dashboard, and automatic terminal log filter for Codex and Antigravity on Windows.
</p>

<p>
  <a href="https://github.com/Realmajidy/AgentGuard/releases/latest"><strong>Download v2.0.1</strong></a> &nbsp;·&nbsp;
  <a href="CHANGELOG.md">Changelog</a> &nbsp;·&nbsp;
  <a href="docs/PRODUCT.md">Docs</a> &nbsp;·&nbsp;
  <a href="SECURITY.md">Security</a> &nbsp;·&nbsp;
  <a href="CONTRIBUTING.md">Contributing</a> &nbsp;·&nbsp;
  <a href="https://github.com/Realmajidy/AgentGuard/issues">Report an Issue</a>
</p>

<p>
  <a href="https://github.com/Realmajidy/AgentGuard/actions/workflows/ci.yml"><img src="https://github.com/Realmajidy/AgentGuard/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-D4D4D4?style=flat-square&labelColor=141414" alt="MIT License" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20x64-FFFFFF?style=flat-square&labelColor=141414" alt="Windows 11 x64" />
  <img src="https://img.shields.io/badge/.NET-10.0-D4D4D4?style=flat-square&labelColor=141414" alt=".NET 10.0" />
</p>

</div>

---

## Download — v2.0.1

Unpackaged **Windows 10 / 11 (x64)** builds with bundled Windows App SDK runtime (requires a local **.NET 10 x64 runtime**).

| File | Size | Notes | Download |
| --- | ---: | --- | :---: |
| `AgentGuard-2.0.1-x64.zip` | 43.15 MB | Portable WinUI 3 dashboard, daemon, CLI wrapper, and launchers | [Download](https://github.com/Realmajidy/AgentGuard/releases/download/v2.0.1/AgentGuard-2.0.1-x64.zip) |
| `Install.ps1` + `Setup.cmd` | < 4 KB | Optional offline SHA-256-verified side-by-side extractor | [Releases](https://github.com/Realmajidy/AgentGuard/releases/tag/v2.0.1) |
| `SHA256SUMS.txt` | < 1 KB | File hashes for verification | [View](https://github.com/Realmajidy/AgentGuard/releases/download/v2.0.1/SHA256SUMS.txt) |

All versions are listed on the [Releases page](https://github.com/Realmajidy/AgentGuard/releases). No Windows service, registry edits, startup entries, or forced elevation.

---

## What It Does

- **Automatic terminal log filtering (Token Guardian):** Condenses repetitive build, test, and progress logs locally for **Codex** (`PreToolUse` literal `.log` read filter + `PostToolUse`) and **Antigravity** (`run_command`, `command_status`, and numbered `read_file` `.log` reads), preserving diagnostics, line numbers, and final lines.
- **Safe hook merging:** Merges AgentGuard entries into project (`.codex/hooks.json`, `.agents/hooks.json`) or user-level (`~/.codex/hooks.json`, `~/.gemini/config/hooks.json`) files while preserving unrelated hooks. Never returns an explicit permission `allow` decision; host clients remain in control.
- **Interactive Token Playground & Analytics:** Compare raw vs. optimized output across four profiles (`Conservative`, `Balanced`, `Aggressive`, `Custom`) with local byte counts, estimated token savings (`4 UTF-8 bytes/token`), daily 30-day charts, and optional cost estimates.
- **Live agent & process monitoring:** Independent background daemon (`AgentGuard.Daemon.exe`) tracking local Codex and Antigravity discovery, process CPU/RAM, read/write I/O deltas, sustained write-rate alerts, and WAL/SHM footprint over a per-user, per-session named pipe (`AgentGuard.v6`).
- **Read-only storage health:** Queries Windows disk inventory (`MSFT_PhysicalDisk` / `MSFT_StorageReliabilityCounter`), native NVMe SMART health logs (`log page 02h`), ATA SMART attributes (WD HDDs), and physical disk read/write activity deltas.
- **Metadata-only project context review:** Scans project directories using optional `.agentguard.json` rules, flags generated files, lockfiles, logs, and optional SHA-256 duplicates, and skips sensitive filenames without modifying any files.
- **Opt-in guarded maintenance & recovery:** Explicit CLI subcommands (requiring `--apply` and agent idle checks) for SQLite WAL checkpoint/VACUUM with verified backups, log quarantine/restore, safe instruction block management, NTFS junction migration/rollback, and bounded `/handoff` formatting.
- **Local-first & private:** Works completely offline. No telemetry, no cloud calls, no prompt exfiltration. Any canonical local fixed drive is supported.

---

## Quick Start

### Run a Release Build

1. Install the **.NET 10 x64 runtime** (or keep a portable `Component\dotnet` folder beside the drive root).
2. Download `AgentGuard-2.0.1-x64.zip` (or keep it with `Install.ps1` and `Setup.cmd` and run `Setup.cmd`).
3. Extract and launch `Launch.cmd` — the dashboard connects to the background daemon or starts it automatically.
4. Open **Token Guardian** to configure project or user-level hooks, or compare logs in the **Playground**.

### CLI & Token Guardian

```powershell
# Filter noisy output from stdin
Get-Content .\build.log | .\ag.cmd sanitize --summary

# Wrap any native executable (streams stdout/stderr separately, preserves exit code)
.\ag.cmd run --lines 80 --tail 15 -- git --no-optional-locks status --short

# Manage hooks in a project directory
.\ag.cmd hooks status "C:\Projects\Example"
.\ag.cmd hooks enable "C:\Projects\Example"

# Review context policy recommendations and local efficiency totals
.\ag.cmd recommend . "src/Program.cs" "dist/app.min.js"
.\ag.cmd /efficiency-report
```

---

## Build from Source

Requires **Windows 10/11 (x64)** and the **.NET 10 SDK** pinned in `global.json` (`10.0.405`).

```powershell
# Standard online restore, Release build, and test run (98 tests)
.\build.ps1 -Configuration Release -Publish

# Or using the dotnet CLI directly
dotnet restore AgentGuard.sln -p:Platform=x64
dotnet build AgentGuard.sln -c Release --no-restore -p:Platform=x64
dotnet test AgentGuard.sln -c Release --no-build -p:Platform=x64
```

Environment overrides:
- `AGENTGUARD_COMPONENT` — optional portable toolchain/cache directory (defaults to `Component` on the repo drive).
- `AGENTGUARD_DOTNET_ROOT` — overrides the .NET SDK path.
- `AGENTGUARD_DOTNET` — overrides the `dotnet.exe` used by generated hook commands.
- `AGENTGUARD_DATA_ROOT` — overrides the daemon/UI/CLI data folder (must be a canonical local fixed-drive path).

To create the release archive and SHA-256-verified installer files after publishing:

```powershell
.\installer\Publish.ps1
```

---

## Verify Integrity (SHA-256)

```powershell
Get-FileHash -Algorithm SHA256 .\AgentGuard-2.0.1-x64.zip
```

| File | SHA-256 |
| --- | --- |
| `AgentGuard-2.0.1-x64.zip` | `616B91E6D76328D24AEEFC024EC4263D48C6565CCA89C3A836CC475AB2405E72` |
| `src/AgentGuard.UI/AgentGuard.UI.exe` | `FF98B5A5265A761CA774849047105B6F9B2B64553DAA1A29DE31E8AF27327AC5` |
| `src/AgentGuard.Daemon/AgentGuard.Daemon.exe` | `0BF3EE6E14D0448F8D6AA29EFBC2396FD3EDB2599B0BF9850C73B9619386FC0C` |
| `src/AgentGuard.Daemon/AgentGuard.Core.dll` | `201F6CA81BBEE063E267DF5DD71033879F48A408938F50FDA1DB50EB0E307B09` |
| `src/AgentGuard.Daemon/AgentGuard.Infrastructure.dll` | `99B460B93F396DD59FB03C78EB1F86BC3AC833B9E6D304C2E90FA2CC1C6E47A8` |
| `src/AgentGuard.Daemon/AgentGuard.Integrations.dll` | `2DF2F4981CBED04C9D6D0AC98684C0C671BF006C4AB87DB77950CFC0B788838D` |

---

## Documentation

- [Product guide](docs/PRODUCT.md) · [Token Guardian & CLI](docs/TOKEN_GUARDIAN.md) · [Live usage measurements](docs/LIVE_USAGE.md)
- [Architecture](docs/ARCHITECTURE.md) · [IPC protocol](docs/IPC_PROTOCOL.md) · [Autonomous monitoring](docs/AUTOMATION.md)
- [Storage metrics](docs/STORAGE_METRICS.md) · [Manual maintenance & recovery](docs/INTEGRATION_GUIDE.md) · [SQLite safety](docs/SQLITE_SAFETY.md)
- [Security model](docs/SECURITY_MODEL.md) · [Build & launch](docs/BUILD_GUIDE.md) · [Testing guide](docs/TESTING_GUIDE.md) · [Release guide](docs/RELEASE.md)

---

## Notes

- **Open source:** Licensed under the [MIT License](LICENSE). Third-party notices are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- **Unsigned build:** Windows SmartScreen may show a warning on first launch. Verify the `SHA-256` hash above or build directly from source.
- **Dashboard shortcuts:** `Ctrl+K` opens local search, `Escape` returns to Dashboard. Closing minimizes to the tray while the daemon continues independently.
- **Independence:** AgentGuard is not affiliated with or endorsed by OpenAI, Google, or Microsoft.
