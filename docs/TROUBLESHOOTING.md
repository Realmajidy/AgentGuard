# Troubleshooting

- **SDK or runtime missing:** `build.ps1` looks for `Component\dotnet` beside the repository drive, then `dotnet.exe` on PATH. Set `AGENTGUARD_COMPONENT` or `AGENTGUARD_DOTNET_ROOT` to override. When launching either EXE directly, set `DOTNET_ROOT` and `DOTNET_ROOT_X64` to the runtime directory.
- **Hook command cannot start:** AgentGuard resolves `dotnet.exe` from `AGENTGUARD_DOTNET`, then `Component\dotnet` beside the workspace drive, then `DOTNET_ROOT_X64`/`DOTNET_ROOT`, then PATH. Run Token Guardian's Check status or Enable or repair again after changing the runtime location so hook commands are regenerated.
- **Hook file was not changed:** The file contains a conflicting AgentGuard value or invalid JSON and is reported as `Custom file preserved`. Repair or remove the conflicting entry manually, then run Enable or repair again.
- **Restore reports a package missing:** Check the exact package/version in the local feed and cache. Use an online restore only if the missing version needs to be fetched into the Component cache.
- **Disconnected dashboard:** Run the daemon separately in the same Windows account and session. The dashboard retries automatically. Check the daemon's console for startup or pipe errors.
- **Settings unavailable:** Keep the current `settings.json` and `settings.json.bak` until you can inspect them. Version 1 accepts a `schemaVersion` of 1 and a `statusRefreshSeconds` value from 2 through 60; unknown fields are ignored. Restart the daemon after repairing the file.
- **Efficiency ledger is rejected:** Unknown fields are ignored, but invalid totals or per-client usage counters are preserved and reported. Restore the `.bak` copy beside `efficiency.json` or keep the invalid file for inspection.
