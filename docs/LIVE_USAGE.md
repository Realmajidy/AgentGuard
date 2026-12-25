# AgentGuard 2.0.1 live checks

The test used 280 repetitions of `info Restoring cached packages`, one warning with ID AG123 and a final success line. Both clients kept the warning and reported 251 condensed lines with the updated filter. The two comparisons use different client accounting conventions. These are individual runs with synthetic log content.

| Client and condition | Input excluding cache | Cache read | Input including cache | Output |
|---|---:|---:|---:|---:|
| Codex baseline | 4,998 | 25,984 | 30,982 | 52 |
| Codex filtered | 3,500 | 25,984 | 29,484 | 52 |
| Antigravity desktop baseline | 16,835 | 13,893 | 30,728 | 349 |
| Antigravity desktop filtered | 16,655 | 11,641 | 28,296 | 320 |

Codex CLI 0.179.0-alpha.5.1 ran the same read-only task with ChatGPT authentication and one Get-Content command. Its turn.completed event includes cache reads in input_tokens. The filtered trial used invocation-only hook trust after verifying the registered commands. The account still needs to trust the two global definitions for ordinary use. The earlier post-tool-only implementation returned shortened feedback but the original result still reached the model in code mode. A separate blocking test achieved 29,714 input tokens but could signal a tool failure. The deployed pre-tool filter keeps the successful exit and reduced the observed command output from 9,199 to 1,172 characters.

Antigravity App 2.39.0.0 used gemini-helium-xhigh and one read_file call per fresh conversation. The first baseline and the final trial each had two PLANNER_RESPONSE entries. Their input_tokens and cache_read_tokens fields are shown separately and added once in the total. Before filtering, the second request used 2,943 input plus 13,893 cached tokens. After filtering it used 2,773 plus 11,641. Two intermediate trials with the old hook layout still returned zero condensed lines and 30,700 and 30,699 combined input tokens. The final configuration nests command handlers inside the matched group. The Antigravity CLI eligibility error was independent of this desktop test.

No billing data was requested. Cache behavior, reasoning, prompts and other context can vary. Dashboard counters track local text reductions and cannot establish provider savings. The automatic prefilter is limited to simple literal .log reads. Other tools and complex commands may pass through unchanged. Numbered file reads only collapse adjacent repeated informational lines while keeping diagnostic numbers and the protected tail.
