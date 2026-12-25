---
name: efficiency-report
description: Show measured AgentGuard output filtering, handoffs and current local daemon metrics when the user requests /efficiency-report.
---

Run the local AgentGuard executable with argument /efficiency-report. Report the measured input and output bytes, repeated and omitted lines, handoff count and the live agent and storage information it returns. Preserve unavailable fields. Clearly label the four-byte heuristic as estimated context reduction. Never claim savings in billed tokens or SSD lifetime. If the executable or ledger is unavailable, describe the limitation without fabricating a report.

Respect the user's existing AGENTGUARD_DATA_ROOT. If the executable cannot start, set DOTNET_ROOT and DOTNET_ROOT_X64 to the matching .NET 10 runtime directory or ask the user before continuing.
