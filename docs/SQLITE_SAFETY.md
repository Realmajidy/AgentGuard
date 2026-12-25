# SQLite maintenance

AgentGuard inspects top-level .db and .sqlite files and their WAL and SHM metadata under a selected local-drive profile's .gemini/antigravity/conversations directory. Inspection does not open a database. Eligibility in the listing is preliminary. Active agent candidates, open handles, rollback journals, protected names, hard links and reparse points block changes. Scheduled changes require explicit entries in the automation lists.

The provider is Microsoft.Data.Sqlite.Core with the SQLite library supplied by Windows through SQLitePCLRaw.provider.winsqlite3. Maintenance opens only an existing database with private cache, memory temp storage and pooling disabled. The engine requests exclusive locking, checks integrity and space on the data drive, creates an online SQLite backup and verifies it before the requested SQL operation. Opening and closing a writable SQLite connection can itself checkpoint a WAL. SQLite owns journal and shared-memory cleanup.

Checkpoint requires a nonempty WAL. VACUUM is separate and requires free pages and verified integer rowid aliases on application tables. A running SQL statement may finish before a cancellation or process restart can be observed. Checks occur at operation boundaries. Use a private, idle profile. Unsupported SQLite features or schemas can prevent maintenance.

Every operation records its source and ID before opening SQLite. A verified backup has a verified.json receipt with SHA-256. Use recover-db to reconstruct a separate checked database under that receipt. The original, its sidecars and the backup stay available. Review the reconstructed database before choosing a replacement workflow for the owning application. Pending receipts without a verified backup require inspection. A change in main-file and WAL bytes excludes backup storage and cannot establish net free space.

[SQLite online backup](https://sqlite.org/backup.html) · [SQLite VACUUM](https://sqlite.org/lang_vacuum.html) · [WAL checkpoint](https://sqlite.org/pragma.html#pragma_wal_checkpoint)
