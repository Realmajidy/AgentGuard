## Summary

<!-- Briefly describe what changed and why. -->

## Type of Change

- [ ] Bug fix
- [ ] New feature
- [ ] Documentation / tooling
- [ ] Refactor / maintenance

## Verification

- [ ] `dotnet build AgentGuard.sln -c Release -p:Platform=x64` succeeds
- [ ] `dotnet test AgentGuard.sln -c Release --no-build -p:Platform=x64` passes
- [ ] No hardcoded personal paths, secrets, or release binaries included
