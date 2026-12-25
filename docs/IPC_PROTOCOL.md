# Named pipe protocol

The local endpoint name contains the Windows user SID and session ID: `AgentGuard.v6.<SID>.<session>`. The server DACL grants the current user access and explicitly denies the network identity. Both endpoints verify the peer's Windows session ID. The client also verifies the Windows owner through the current-user pipe option. Version 2.0 introduced the `v6` pipe, lease and data-root namespace while keeping protocol version `5` for the wire messages.

Each message is a little-endian signed 32-bit byte count followed by that many UTF-8 bytes containing one JSON object. Requests are limited to 4096 bytes and replies to 262144 bytes. Non-positive and oversized lengths close the connection.

Requests have a numeric `version` and an `operation`. The client sends `hello` with version `5` first. The server returns `ok` for the supported version. After negotiation, `ping` returns `ok`, `status` returns a typed status snapshot and `disconnect` closes the connection without a reply. Version 3 adds nullable automation status including watched roots, projects, last results, recovery and alerts. Disk entries add nullable hostWriteBytes, mediaErrors and criticalWarning. Version 4 adds nullable ATA SMART attributes and a bounded raw physical disk counter history. Version 5 adds optional processor load and working set fields. Upgrade both executables together.

Responses have a `version`, a `kind` and optional `status` or `error` fields. The status includes the daemon PID, application version, UTC start time, UI refresh interval and configuration state. Error values are `invalid-message`, `unsupported-version`, `hello-required` and `unknown-operation`. Invalid JSON or unrecognized fields receive an error within the client's allotted time.

The server accepts one connection at a time and enforces a four-second connection deadline. The UI uses a two-second overall deadline per status read, then reconnects on the next poll. The protocol currently provides status and liveness only; it has no configuration, filesystem or optimization commands.

[Windows named pipe security](https://learn.microsoft.com/en-us/windows/win32/ipc/named-pipe-security-and-access-rights)
