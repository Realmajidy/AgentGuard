# Development guide

Build the solution after changes with `.\build.ps1 -Offline`. Central package versions live at the root and x64 is the supported build platform. Add OS implementations to Infrastructure and keep cross-process messages in Contracts. Compose dependencies at the process entry points.

Use disposable fixtures and keep live agent data out of test runs. Update the IPC version and test both negotiation and reconnect behavior when changing incompatible wire contracts. Use UTC for persisted timestamps.

Settings are loaded at daemon start and whenever `settings.json` changes; a reload keeps in-memory session counters, alerts and disk history. Unknown JSON members are ignored and schema 1 files that omit new fields inherit their defaults. Use the canonical path policy in `LocalPathPolicy` and `MaintenanceScope.CheckPath` for every configured or user-supplied path. Example settings.json in the daemon data directory follow.

```json
{
  "schemaVersion": 1,
  "statusRefreshSeconds": 5,
  "sampleSeconds": 5,
  "alertMbPerMinute": 100,
  "sustainedSeconds": 10,
  "cooldownSeconds": 300
}
```

Schema 1 files that omit new fields inherit their defaults. See [metric definitions](STORAGE_METRICS.md).
