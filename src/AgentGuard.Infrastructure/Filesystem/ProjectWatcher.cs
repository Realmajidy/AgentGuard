namespace AgentGuard.Infrastructure.Filesystem;

public sealed record ProjectInventory(string[] Paths, bool Partial);

public sealed class ProjectWatcher(string[] roots) : IDisposable
{
    private static readonly HashSet<string> Exclude = new(StringComparer.OrdinalIgnoreCase)
        { "node_modules", ".git", "bin", "obj", "dist", "build", ".cache", ".vs", "target", ".agentguard" };
    private static readonly HashSet<string> Markers = new(StringComparer.OrdinalIgnoreCase)
        { ".git", "package.json", "Cargo.toml", "go.mod", "pyproject.toml", "pubspec.yaml", "pom.xml", "composer.json" };
    private readonly Dictionary<string, FileSystemWatcher> watchers = new(StringComparer.OrdinalIgnoreCase);
    private long revision;
    private int broken;
    private long observed;
    private TimeSpan next;
    private TimeSpan deadline;
    private TimeSpan? burst;
    private volatile ProjectInventory current = new([], false);
    public ProjectInventory Current => current;

    private void Changed(object sender, FileSystemEventArgs e)
    {
        static bool Relevant(string? name) => name != null &&
            !name.Split('\\').SkipLast(1).Any(Exclude.Contains);
        if (Relevant(e.Name) || e is RenamedEventArgs old && Relevant(old.OldName))
            Interlocked.Increment(ref revision);
    }

    private void Failed(object sender, ErrorEventArgs e)
    {
        Interlocked.Exchange(ref broken, 1);
        Interlocked.Increment(ref revision);
    }

    public async Task RunAsync(TimeProvider clock, CancellationToken token)
    {
        if (roots.Length == 0) return;
        long start = clock.GetTimestamp();
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
        do
        {
            Poll(clock.GetElapsedTime(start), token);
        } while (await timer.WaitForNextTickAsync(token));
    }

    public void Poll(TimeSpan now, CancellationToken token)
    {
        var version = Interlocked.Read(ref revision);
        if (version != observed)
        {
            observed = version;
            burst ??= now;
            next = TimeSpan.FromTicks(Math.Min(deadline.Ticks, Math.Min((burst.Value + TimeSpan.FromSeconds(10)).Ticks,
                (now + TimeSpan.FromSeconds(2)).Ticks)));
        }
        if (now < next) return;
        burst = null;
        if (Interlocked.Exchange(ref broken, 0) != 0) Dispose();
        var paths = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        bool partial = false, missing = false;
        foreach (var root in roots)
        {
            try
            {
                MaintenanceScope.CheckPath(root);
                if (!watchers.ContainsKey(root))
                {
                    var watcher = new FileSystemWatcher(root)
                    {
                        IncludeSubdirectories = true,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
                    };
                    watchers.Add(root, watcher);
                    watcher.Created += Changed;
                    watcher.Deleted += Changed;
                    watcher.Renamed += Changed;
                    watcher.Error += Failed;
                    watcher.EnableRaisingEvents = true;
                }
                Scan(root, paths, ref partial, token);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or System.ComponentModel.Win32Exception)
            {
                if (watchers.Remove(root, out var watcher)) watcher.Dispose();
                partial = missing = true;
            }
        }
        current = new(paths.ToArray(), partial);
        deadline = next = now + TimeSpan.FromSeconds(missing ? 30 : 600);
    }

    private static void Scan(string root, SortedSet<string> paths, ref bool partial, CancellationToken token)
    {
        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((root, 0));
        int budget = 8192;
        while (queue.TryDequeue(out var item))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                MaintenanceScope.CheckPath(item.Path);
                foreach (var entry in new DirectoryInfo(item.Path).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (budget-- <= 0) { partial = true; return; }
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    bool directory = (entry.Attributes & FileAttributes.Directory) != 0;
                    if (Markers.Contains(entry.Name) || !directory &&
                        entry.Extension.ToLowerInvariant() is ".csproj" or ".sln" or ".slnx" or ".fsproj")
                    {
                        if (!paths.Contains(item.Path) && paths.Count >= 48) { partial = true; return; }
                        paths.Add(item.Path);
                    }
                    if (!directory || Exclude.Contains(entry.Name)) continue;
                    if (item.Depth >= 6 || entry.FullName.Length > 240) partial = true;
                    else queue.Enqueue((entry.FullName, item.Depth + 1));
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                if (item.Depth == 0) throw;
                partial = true;
            }
        }
    }

    public void Dispose()
    {
        foreach (var watcher in watchers.Values) watcher.Dispose();
        watchers.Clear();
    }
}
