using AgentGuard.Infrastructure.Filesystem;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace AgentGuard.Infrastructure.Sqlite;

public sealed record DatabaseFile(string Path, string Database, long Bytes, DateTime ModifiedUtc,
    bool SuspectedActive, string Eligibility);

public sealed class SqliteOptimizer(MaintenanceScope scope)
{
    private static readonly Lazy<bool> Provider = new(() =>
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
        SQLitePCL.raw.FreezeProvider();
        return true;
    });

    public static void Initialize() => _ = Provider.Value;

    public static string Conversations(string path)
    {
        MaintenanceScope.CheckPath(path);
        if (!path.EndsWith(@"\.gemini\antigravity\conversations", StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(path))
        {
            throw new InvalidDataException("Select the Antigravity conversations directory.");
        }
        return path;
    }

    public IEnumerable<DatabaseFile> Inspect(string root, bool active)
    {
        foreach (var item in new DirectoryInfo(Conversations(root)).EnumerateFiles())
        {
            var suffix = item.Extension.ToLowerInvariant();
            if (suffix is not (".db" or ".sqlite" or ".db-wal" or ".db-shm" or ".sqlite-wal" or ".sqlite-shm") ||
                item.Attributes.HasFlag(FileAttributes.ReparsePoint) || Protected(item.Name))
            {
                continue;
            }
            var sidecar = suffix.Contains('-');
            var database = sidecar ? item.FullName[..^4] : item.FullName;
            yield return new(item.FullName, database, item.Length, item.LastWriteTimeUtc, active,
                active ? "Blocked by activity" : sidecar ? "Sidecar only" : "Requires exclusive checks");
        }
    }

    private static bool Protected(string name) =>
        name.Contains("state.vscdb", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("token", StringComparison.OrdinalIgnoreCase);

    public string Maintain(string path, bool vacuum, CancellationToken token)
    {
        path = MaintenanceScope.CheckPath(path);
        Conversations(Path.GetDirectoryName(path)!);
        if (Path.GetExtension(path).ToLowerInvariant() is not (".db" or ".sqlite") || Protected(Path.GetFileName(path)))
        {
            throw new InvalidDataException("Unsupported or protected database.");
        }
        scope.RequireIdle();
        token.ThrowIfCancellationRequested();
        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
        {
            var file = MaintenanceScope.CheckPath(path + suffix);
            if (suffix == "" || File.Exists(file))
            {
                MaintenanceScope.CheckExclusive(file);
            }
        }
        if (File.Exists(path + "-journal"))
        {
            throw new InvalidDataException("Rollback journal present. Let the owning application recover first.");
        }
        if (!vacuum && (!File.Exists(path + "-wal") || new FileInfo(path + "-wal").Length == 0))
        {
            return "No nonempty WAL found.";
        }
        var originalBytes = Size(path);
        scope.RequireSpace(checked(originalBytes * 4));
        Initialize();
        var folder = scope.Begin(vacuum ? "vacuum" : "checkpoint", path);
        var backupPath = Path.Combine(folder, "backup.sqlite");
        using (var source = Open(path, SqliteOpenMode.ReadWrite))
        {
            Execute(source, "PRAGMA temp_store=MEMORY");
            Execute(source, "PRAGMA trusted_schema=OFF");
            if (!string.Equals(Execute(source, "PRAGMA locking_mode=EXCLUSIVE") as string, "exclusive",
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Exclusive SQLite access unavailable.");
            }
            Execute(source, "BEGIN EXCLUSIVE");
            Execute(source, "COMMIT");
            Verify(source);
            if (vacuum)
            {
                if (Convert.ToInt64(Execute(source, "PRAGMA freelist_count")) == 0)
                {
                    throw new InvalidOperationException("No free pages eligible for VACUUM.");
                }
                // VACUUM can renumber implicit rowids. Only accept tables with a verified rowid alias.
                const string unsafeTables = """
                    SELECT count(*) FROM sqlite_master AS t
                    WHERE t.type = 'table' AND t.name NOT LIKE 'sqlite_%' AND
                       (t.sql LIKE 'CREATE VIRTUAL%' OR
                        NOT EXISTS (SELECT 1 FROM pragma_table_info(t.name)
                                    WHERE pk = 1 AND upper(type) = 'INTEGER') OR
                        EXISTS (SELECT 1 FROM pragma_index_list(t.name) WHERE origin = 'pk'))
                    """;
                if (Execute(source, unsafeTables) is not 0L)
                {
                    throw new InvalidOperationException("Cannot verify stable row identifiers for VACUUM.");
                }
            }
            token.ThrowIfCancellationRequested();
            scope.RequireIdle();
            using (var backup = Open(backupPath, SqliteOpenMode.ReadWriteCreate))
            {
                source.BackupDatabase(backup);
                Verify(backup);
            }
            MaintenanceScope.Record(folder, "verified", new { originalBytes, hash = MaintenanceScope.Hash(backupPath) });
            token.ThrowIfCancellationRequested();
            scope.RequireSpace(checked(originalBytes * 2));
            scope.RequireIdle();
            if (vacuum)
            {
                Execute(source, "VACUUM");
            }
            else if (Execute(source, "PRAGMA wal_checkpoint(TRUNCATE)") is not 0L)
            {
                throw new IOException("Checkpoint busy. Backup retained.");
            }
            Verify(source);
        }
        var finalBytes = Size(path);
        MaintenanceScope.Record(folder, "completed", new { originalBytes, finalBytes });
        return $"{Path.GetFileName(folder)} Â· database and WAL bytes {originalBytes} â†’ {finalBytes}. Backup retained.";
    }

    public string Recover(string path, string id)
    {
        scope.RequireIdle();
        MaintenanceScope.CheckPath(path);
        Conversations(Path.GetDirectoryName(path)!);
        if (Protected(Path.GetFileName(path)) || Path.GetExtension(path).ToLowerInvariant() is not (".db" or ".sqlite"))
        {
            throw new InvalidDataException("Unsupported or protected database.");
        }
        var folder = MaintenanceScope.CheckPath(Path.Combine(scope.Storage, Guid.ParseExact(id, "N").ToString("N")));
        using var pending = JsonDocument.Parse(File.ReadAllBytes(MaintenanceScope.CheckPath(Path.Combine(folder, "pending.json"))));
        var operation = pending.RootElement.GetProperty("operation").GetString();
        if (operation is not ("checkpoint" or "vacuum"))
        {
            throw new InvalidDataException("Expected a SQLite receipt.");
        }
        scope.Receipt(id, operation, path);
        using var verified = JsonDocument.Parse(File.ReadAllBytes(MaintenanceScope.CheckPath(Path.Combine(folder, "verified.json"))));
        var backup = MaintenanceScope.CheckPath(Path.Combine(folder, "backup.sqlite"));
        if (MaintenanceScope.Hash(backup) != verified.RootElement.GetProperty("hash").GetString())
        {
            throw new InvalidDataException("Backup integrity verification failed.");
        }
        Initialize();
        scope.RequireSpace(new FileInfo(backup).Length * 2);
        var recovered = MaintenanceScope.CheckPath(Path.Combine(folder, "recovered-" + Guid.NewGuid().ToString("N") + ".sqlite"));
        using var input = Open(backup, SqliteOpenMode.ReadOnly);
        Verify(input);
        scope.RequireIdle();
        using var output = Open(recovered, SqliteOpenMode.ReadWriteCreate);
        input.BackupDatabase(output);
        Verify(output);
        MaintenanceScope.Record(folder, Path.GetFileNameWithoutExtension(recovered), new { utc = DateTimeOffset.UtcNow });
        return recovered;
    }

    private static long Size(string path) => new FileInfo(path).Length +
        (File.Exists(path + "-wal") ? new FileInfo(path + "-wal").Length : 0);

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = mode, Pooling = false, Cache = SqliteCacheMode.Private, DefaultTimeout = 1
        };
        var connection = new SqliteConnection(builder.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void Verify(SqliteConnection connection)
    {
        if (Execute(connection, "PRAGMA quick_check") as string != "ok")
        {
            throw new InvalidDataException("SQLite integrity check failed.");
        }
    }

    private static object? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
