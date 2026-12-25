# Security & Privacy

## Supported Version

| Version | Supported |
| --- | --- |
| `2.0.x` (latest) | Yes |
| `< 2.0.0` | No — please update to the latest release |

## Downloading Safely

- Download **AgentGuard** only from this repository's official **Releases** page.
- Verify the `SHA-256` checksum from `SHA256SUMS.txt` before extracting or running any file.
- Both the dashboard (`AgentGuard.UI.exe`) and daemon (`AgentGuard.Daemon.exe`) run as the signed-in Windows user with no service registration, startup entry, or forced privilege elevation.
- Log filtering, previews, efficiency counters, and project scans run locally. Nothing is transmitted to an external server or model provider.

## Security Boundaries

See [docs/SECURITY_MODEL.md](docs/SECURITY_MODEL.md) for the full threat model, including:

- Per-user, per-session named pipe IPC (`AgentGuard.v6`) with explicit network-identity denial.
- Canonical local fixed-drive path validation rejecting UNC paths, device paths, relative segments, alternate data streams, and reparse points along existing ancestors.
- Opt-in hooks that preserve unrelated entries, leave permission decisions to the host client, and fail open on malformed input.
- Explicit `--apply` flags, agent-idle checks, writer locks, and verified backups/receipts for maintenance operations.

## Reporting a Vulnerability

Do **not** open a public Issue containing vulnerability details, private logs, conversation databases, API keys, tokens, or personal paths.

1. Use **Security → Report a vulnerability** on GitHub if available, or contact the maintainer privately.
2. Include the AgentGuard version, Windows version, steps to reproduce, and redacted diagnostic details (no raw logs or secrets).
