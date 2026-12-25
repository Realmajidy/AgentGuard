using AgentGuard.Infrastructure.Filesystem;

namespace AgentGuard.Infrastructure.Logging;

public sealed record LogCandidate(string Path, long Bytes, DateTime ModifiedUtc);

public sealed class LogCleaner(MaintenanceScope scope, string approvedDirectory, int days = 7, int maxMb = 25,
    TimeProvider? clock = null)
{
    private readonly string root = MaintenanceScope.CheckPath(approvedDirectory);
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    public IEnumerable<LogCandidate> Preview()
    {
        if (days < 1 || maxMb < 1 || Path.GetFileName(root).ToLowerInvariant() is not ("logs" or "log"))
        {
            throw new InvalidDataException("Select an approved log or logs directory and positive limits.");
        }
        foreach (var file in new DirectoryInfo(MaintenanceScope.CheckPath(root)).EnumerateFiles())
        {
            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                file.Extension.ToLowerInvariant() is not (".log" or ".txt") ||
                file.Name.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
                file.Name.Contains("credential", StringComparison.OrdinalIgnoreCase) ||
                file.Name.Contains("token", StringComparison.OrdinalIgnoreCase) ||
                file.Name.Contains("state.vscdb", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (file.LastWriteTimeUtc < time.GetUtcNow().UtcDateTime.AddDays(-days) || file.Length > maxMb * 1_000_000L)
            {
                yield return new(file.FullName, file.Length, file.LastWriteTimeUtc);
            }
        }
    }

    public string Quarantine(LogCandidate selected)
    {
        scope.RequireIdle();
        var current = Preview().SingleOrDefault(item => item == selected)
            ?? throw new InvalidOperationException("The selected log changed or is no longer eligible.");
        MaintenanceScope.CheckExclusive(current.Path);
        var folder = scope.Begin("quarantine", current.Path);
        var target = Path.Combine(folder, "log.data");
        MaintenanceScope.Record(folder, "original", current);
        scope.RequireIdle();
        File.Move(current.Path, target);
        if (new FileInfo(target).Length != current.Bytes)
        {
            throw new IOException($"Log changed during quarantine. Recover from {folder}.");
        }
        MaintenanceScope.Record(folder, "completed", new { current.Bytes });
        return Path.GetFileName(folder);
    }

    public void Restore(string name, string id)
    {
        if (Path.GetFileName(name) != name || Path.GetExtension(name).ToLowerInvariant() is not (".log" or ".txt"))
        {
            throw new InvalidDataException("Expected a log filename.");
        }
        var original = MaintenanceScope.CheckPath(Path.Combine(root, name));
        var folder = scope.Receipt(id, "quarantine", original);
        var stored = MaintenanceScope.CheckPath(Path.Combine(folder, "log.data"));
        scope.RequireIdle();
        MaintenanceScope.CheckExclusive(stored);
        File.Move(stored, original);
        MaintenanceScope.Record(folder, "restored", new { utc = DateTimeOffset.UtcNow });
    }
}
