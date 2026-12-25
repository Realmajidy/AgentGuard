using System.Text;
using System.Runtime.InteropServices;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Infrastructure.Sqlite;
using AgentGuard.Integrations;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AgentGuard.Safety.Tests;

public sealed class MaintenanceTests : IDisposable
{
    private readonly string root = Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"));
    private readonly MaintenanceScope scope;
    private readonly string conversations;
    private bool active;

    public MaintenanceTests()
    {
        scope = new(Path.Combine(root, "operations"), () => active);
        conversations = Directory.CreateDirectory(Path.Combine(root, @".gemini\antigravity\conversations")).FullName;
    }

    [Theory]
    [InlineData("codex", "AGENTS.md")]
    [InlineData("antigravity", @".agents\rules\lean-ops.md")]
    public void RulesPreserveUserBytesAndRecover(string agent, string relative)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "راهنما\r\n", Encoding.Unicode);
        var original = File.ReadAllBytes(path);
        var installer = new PluginInstaller(scope);
        var id = installer.Apply(root, agent, "install");
        Assert.Equal("Unchanged", installer.Apply(root, agent, "install"));
        Assert.Equal("Current", installer.Apply(root, agent, "validate"));
        Assert.Contains(SafeMarkerEditor.Start, File.ReadAllText(path));
        installer.Apply(root, agent, "restore", id);
        Assert.Equal(original, File.ReadAllBytes(path));
        installer.Apply(root, agent, "install");
        installer.Apply(root, agent, "uninstall");
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void RulesRejectConflictAndKeepLaterEdits()
    {
        var path = Path.Combine(root, "AGENTS.md");
        var installer = new PluginInstaller(scope);
        var id = installer.Apply(root, "codex", "install");
        File.AppendAllText(path, "\nuser\n");
        Assert.Throws<InvalidOperationException>(() => installer.Apply(root, "codex", "restore", id));
        installer.Apply(root, "codex", "uninstall");
        Assert.Equal("\nuser\n", File.ReadAllText(path));
        File.AppendAllText(path, SafeMarkerEditor.Start + "\n" + SafeMarkerEditor.Start + "\n" + SafeMarkerEditor.End);
        Assert.Throws<InvalidDataException>(() => installer.Apply(root, "codex", "install"));
    }

    [Theory]
    [InlineData(@"\\server\share\log")]
    [InlineData(@"relative\log")]
    [InlineData(@"G:\data\..\x")]
    [InlineData(@"G:\data\file:alternate")]
    [InlineData(@"G:\")]
    public void UnsafeRootsFail(string path) => Assert.Throws<InvalidDataException>(() => MaintenanceScope.CheckPath(path));

    [Fact]
    public void OtherLocalDrivesAreAccepted()
    {
        Assert.Equal(@"C:\data\log", MaintenanceScope.CheckPath(@"C:\data\log"));
    }

    [Fact]
    public void LogsSkipUnknownAndLockedFilesAndRestoreWithoutOverwrite()
    {
        var logs = Directory.CreateDirectory(Path.Combine(root, "logs")).FullName;
        var file = Path.Combine(logs, "app.log");
        foreach (var name in new[] { file, Path.Combine(logs, "auth.txt"), Path.Combine(logs, "other.dat") })
        {
            File.WriteAllText(name, "original");
            File.SetLastWriteTimeUtc(name, DateTime.UtcNow.AddDays(-9));
        }
        var cleaner = new LogCleaner(scope, logs);
        var candidate = Assert.Single(cleaner.Preview());
        using (File.OpenRead(file))
        {
            Assert.Throws<IOException>(() => cleaner.Quarantine(candidate));
        }
        var id = cleaner.Quarantine(candidate);
        Assert.False(File.Exists(file));
        File.WriteAllText(file, "new");
        Assert.Throws<IOException>(() => cleaner.Restore("app.log", id));
        File.Move(file, file + ".new");
        cleaner.Restore("app.log", id);
        Assert.Equal("original", File.ReadAllText(file));
    }

    [Fact]
    public void ActiveAgentsBlockAllChangesAndProtectedDatabasesAreSkipped()
    {
        var db = Path.Combine(conversations, "sample.db");
        var state = Path.Combine(conversations, "state.vscdb");
        File.WriteAllText(db, "fixture");
        File.WriteAllText(state, "protected");
        var optimizer = new SqliteOptimizer(scope);
        Assert.Single(optimizer.Inspect(conversations, true));
        active = true;
        Assert.Throws<InvalidOperationException>(() => optimizer.Maintain(db, true, default));
        Assert.Throws<InvalidOperationException>(() => new PluginInstaller(scope).Apply(root, "codex", "install"));
        Assert.Throws<InvalidOperationException>(() =>
            new JunctionManager(scope).Migrate(conversations, Path.Combine(root, "new"), default));
        active = false;
        Assert.Throws<InvalidDataException>(() => optimizer.Maintain(state, false, default));
        Assert.Equal("protected", File.ReadAllText(state));
    }

    [Fact]
    public void SqliteVacuumRetainsVerifiedBackupAndRejectsOpenDatabase()
    {
        SqliteOptimizer.Initialize();
        var db = Path.Combine(conversations, "fixture.db");
        var optimizer = new SqliteOptimizer(scope);
        using (var connection = new SqliteConnection($"Data Source={db};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE t(id INTEGER PRIMARY KEY,x); INSERT INTO t(x) VALUES(zeroblob(100000)), (42); DELETE FROM t WHERE id=1;";
            command.ExecuteNonQuery();
            Assert.Throws<IOException>(() => optimizer.Maintain(db, true, default));
        }
        var before = new FileInfo(db).Length;
        optimizer.Maintain(db, true, default);
        Assert.True(new FileInfo(db).Length < before);
        var folder = Assert.Single(Directory.GetDirectories(scope.Storage));
        var recovered = optimizer.Recover(db, Path.GetFileName(folder));
        foreach (var path in new[] { db, Path.Combine(folder, "backup.sqlite"), recovered })
        {
            using var check = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
            check.Open();
            using var command = check.CreateCommand();
            command.CommandText = "SELECT x FROM t";
            Assert.Equal(42L, command.ExecuteScalar());
        }
    }

    [Fact]
    public void CheckpointUsesSQLiteAndKeepsRows()
    {
        SqliteOptimizer.Initialize();
        var db = Path.Combine(conversations, "wal.db");
        using (var connection = new SqliteConnection($"Data Source={db};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=WAL; CREATE TABLE test(x); INSERT INTO test VALUES(123)";
            command.ExecuteNonQuery();
            var persist = 1;
            // SQLITE_FCNTL_PERSIST_WAL leaves a real, idle WAL for this disposable fixture.
            Assert.Equal(0, sqlite3_file_control(connection.Handle!.DangerousGetHandle(), "main", 10, ref persist));
        }
        Assert.True(new FileInfo(db + "-wal").Length > 0);
        new SqliteOptimizer(scope).Maintain(db, false, default);
        Assert.True(!File.Exists(db + "-wal") || new FileInfo(db + "-wal").Length == 0);
        using var check = new SqliteConnection($"Data Source={db};Mode=ReadOnly;Pooling=False");
        check.Open();
        using var query = check.CreateCommand();
        query.CommandText = "SELECT x FROM test";
        Assert.Equal(123L, query.ExecuteScalar());
    }

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int sqlite3_file_control(IntPtr database, string name, int operation, ref int enabled);

    [Fact]
    public void JunctionRoundTripPreservesOriginalAndDestination()
    {
        var destination = Path.Combine(root, "copy");
        var manager = new JunctionManager(scope);
        var db = Path.Combine(conversations, "sample.db");
        File.WriteAllText(db, "original");
        Directory.CreateDirectory(Path.Combine(conversations, "empty"));
        Assert.Throws<InvalidDataException>(() => manager.Migrate(conversations, root, default));
        var id = manager.Migrate(conversations, destination, default);
        Assert.Equal(destination, new DirectoryInfo(conversations).LinkTarget);
        Assert.Throws<InvalidDataException>(() => MaintenanceScope.CheckPath(db));
        File.WriteAllText(db, "changed");
        manager.Rollback(conversations, id, default);
        Assert.Null(new DirectoryInfo(conversations).LinkTarget);
        Assert.Equal("original", File.ReadAllText(db));
        Assert.Equal("changed", File.ReadAllText(Path.Combine(destination, "sample.db")));
        Assert.True(Directory.Exists(Path.Combine(conversations, "empty")));
    }

    [Fact]
    public void ReactivationBeforeSwitchPreservesOriginal()
    {
        var checks = 0;
        var interrupt = new MaintenanceScope(scope.Storage, () => ++checks == 3);
        var db = Path.Combine(conversations, "sample.db");
        File.WriteAllText(db, "preserved");
        Assert.Throws<InvalidOperationException>(() =>
            new JunctionManager(interrupt).Migrate(conversations, Path.Combine(root, "copy"), default));
        Assert.Equal("preserved", File.ReadAllText(db));
        Assert.Null(new DirectoryInfo(conversations).LinkTarget);
    }

    public void Dispose()
    {
        if (root.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
