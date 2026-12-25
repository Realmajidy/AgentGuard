using System.Diagnostics;
using System.Text.Json;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Infrastructure.Sqlite;
using AgentGuard.Infrastructure.Windows;
using AgentGuard.Integrations;

namespace AgentGuard.Daemon.Hosting;

internal static class MaintenanceCommands
{
    private static readonly AgentDetector Detector = new();

    internal static bool Active()
    {
        var processes = Process.GetProcesses();
        try
        {
            return processes.Any(p => Detector.Adapters.Any(a => a.Candidate(p.ProcessName)));
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    public static int Run(string[] args, string data)
    {
        var policy = new AgentGuard.Infrastructure.Storage.JsonSettingsStore(data).LoadAsync(CancellationToken.None).GetAwaiter().GetResult().Settings;
        var scope = new MaintenanceScope(Path.Combine(data, "operations"), Active);
        using var stop = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += handler;
        try
        {
            using var lease = InstanceLease.TryAcquire("AgentGuard.Maintenance")
                ?? throw new InvalidOperationException("Maintenance already running.");
            var sqlite = new SqliteOptimizer(scope);
            var rules = new PluginInstaller(scope);
            var junction = new JunctionManager(scope);
            if (args is ["inspect", var conversations])
            {
                Print(sqlite.Inspect(conversations, Active()));
            }
            else if (args is ["logs", var logs])
            {
                Print(new LogCleaner(scope, logs, policy.LogDays, policy.MaxLogMb).Preview());
            }
            else if (args is ["receipts"])
            {
                if (Directory.Exists(scope.Storage))
                {
                    foreach (var directory in Directory.EnumerateDirectories(scope.Storage))
                    {
                        var pending = MaintenanceScope.CheckPath(Path.Combine(directory, "pending.json"));
                        if (File.Exists(pending))
                        {
                            var state = File.Exists(Path.Combine(directory, "restored.json")) ? "restored" :
                                File.Exists(Path.Combine(directory, "completed.json")) ? "completed" : "pending";
                            Console.WriteLine($"{Path.GetFileName(directory)} {state} {File.ReadAllText(pending)}");
                        }
                    }
                }
            }
            else if (args is ["rules", var agent, var root, "validate"])
            {
                Console.WriteLine(rules.Apply(root, agent, "validate"));
            }
            else if (args is [.. var command, "--apply"])
            {
                scope.RequireIdle();
                Directory.CreateDirectory(scope.Storage);
                using var writeLock = File.Open(MaintenanceScope.CheckPath(Path.Combine(scope.Storage, "writer.lock")),
                    FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                Execute(command, scope, sqlite, rules, junction, policy, stop.Token);
            }
            else
            {
                Console.Error.WriteLine("See docs/INTEGRATION_GUIDE.md. Changes require a final --apply argument.");
                return 2;
            }
            return 0;
        }
        finally
        {
            Console.CancelKeyPress -= handler;
        }
    }

    private static void Execute(string[] args, MaintenanceScope scope, SqliteOptimizer sqlite, PluginInstaller rules,
        JunctionManager junction, AgentGuard.Core.Models.GuardianSettings policy, CancellationToken token)
    {
        scope.RequireIdle();
        switch (args)
        {
            case ["recover-db", var originalDb, var backupId]:
                Console.WriteLine(sqlite.Recover(originalDb, backupId));
                break;
            case ["checkpoint" or "vacuum", var database]:
                Console.WriteLine(sqlite.Maintain(database, args[0] == "vacuum", token));
                break;
            case ["quarantine", var file]:
                MaintenanceScope.CheckPath(file);
                var cleaner = new LogCleaner(scope, Path.GetDirectoryName(file)!, policy.LogDays, policy.MaxLogMb);
                var candidate = cleaner.Preview().SingleOrDefault(item =>
                    item.Path.Equals(file, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("Log is not eligible.");
                Console.WriteLine(cleaner.Quarantine(candidate));
                break;
            case ["restore-log", var original, var receipt]:
                MaintenanceScope.CheckPath(original);
                new LogCleaner(scope, Path.GetDirectoryName(original)!).Restore(Path.GetFileName(original), receipt);
                Console.WriteLine("Restored log.");
                break;
            case ["migrate", var source, var destination]:
                Console.WriteLine(junction.Migrate(source, destination, token));
                break;
            case ["rollback", var path, var id]:
                junction.Rollback(path, id, token);
                Console.WriteLine("Original directory verified. Destination retained.");
                break;
            case ["rules", var agent, var root, "install" or "uninstall" or "backup"]:
                Console.WriteLine(rules.Apply(root, agent, args[3]));
                break;
            case ["rules", var adapter, var project, "restore", var previous]:
                Console.WriteLine(rules.Apply(project, adapter, "restore", previous));
                break;
            default:
                throw new ArgumentException("Unsupported maintenance command.");
        }
    }

    private static void Print<T>(IEnumerable<T> rows)
    {
        foreach (var row in rows)
        {
            Console.WriteLine(JsonSerializer.Serialize(row));
        }
    }
}
