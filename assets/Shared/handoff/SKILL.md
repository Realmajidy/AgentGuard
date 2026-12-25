---
name: handoff
description: Prepare a verified AgentGuard session handoff when the user requests /handoff or asks to resume work in a fresh session.
---

Use the conversation and observed results. In Git workspaces inspect git --no-optional-locks status --short and git --no-optional-locks diff --stat when appropriate. Separate your changes from existing edits. Keep secrets out.

Create a UTF-8 JSON object with string fields goal, completed, modifiedFiles, decisions, knownIssues and nextAction. Use at most 24, 36, 32, 28, 28 and 36 words respectively. Include only verified facts. Leave unknown fields null. Ask for the objective or next action if unavailable.

Pipe JSON via stdin to the local AgentGuard executable with argument /handoff. In PowerShell use ConvertTo-Json on a hashtable of data and invoke the executable with &. Keep text out of executable code. Return its six sections verbatim. If the tool is unavailable, state that the handoff is unrecorded and summarize those sections in at most 200 words.

Use UTF-8 for stdin. Respect the user's existing AGENTGUARD_DATA_ROOT. If the executable cannot start, set DOTNET_ROOT and DOTNET_ROOT_X64 to the matching .NET 10 runtime directory or ask the user before continuing.
