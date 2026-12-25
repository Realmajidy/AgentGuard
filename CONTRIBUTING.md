# Contributing to AgentGuard

Thank you for helping improve **AgentGuard**.

## Getting Started

1. Use **Windows 10/11 (x64)** with the **.NET 10 SDK** pinned in `global.json`.
2. Restore, build, and run the test suite:

   ```powershell
   .\build.ps1 -Configuration Release
   ```

   Or use the .NET CLI directly:

   ```powershell
   dotnet restore AgentGuard.sln -p:Platform=x64
   dotnet build AgentGuard.sln -c Release --no-restore -p:Platform=x64
   dotnet test AgentGuard.sln -c Release --no-build -p:Platform=x64
   ```

## Guidelines

- **Keep changes minimal and focused.** Avoid mixing unrelated refactors with bug fixes or new features.
- **No machine-specific paths.** Never hardcode personal drive letters, user directories, or local toolchain locations in code, scripts, docs, or tests.
- **Preserve safety invariants.** Respect canonical path validation, reparse-point blocking, explicit `--apply` confirmation for maintenance, and fail-open behavior in hooks.
- **Write tests.** Add focused xUnit tests under `tests/` for bug fixes and new behavior (filtering, hooks, IPC, storage parsing, or path validation).
- **Never commit build artifacts or local data.** Release archives belong on GitHub Releases; keep `.agentguard/`, `Installed/`, `release/`, `settings.json`, `efficiency.json`, logs, and databases untracked.
- **Match code conventions.** Follow `.editorconfig` and keep C# nullable annotations clean.

## Pull Requests

1. Fork the repository and create a feature branch from `main`.
2. Run `dotnet test AgentGuard.sln -c Release -p:Platform=x64` and verify all tests pass.
3. Open a pull request explaining what changed, why, and how it was tested.
