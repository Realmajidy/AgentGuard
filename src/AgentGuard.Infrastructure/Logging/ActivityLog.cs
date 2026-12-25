using System.Text.Json;
using AgentGuard.Infrastructure.Filesystem;

namespace AgentGuard.Infrastructure.Logging;

public sealed record ActivityItem(DateTimeOffset Time, string Category, string Severity, string Detail);

public sealed class ActivityLog(string directory)
{
    private string FileName => MaintenanceScope.CheckPath(Path.Combine(directory, "activity.jsonl"));
    public string? Error { get; private set; }

    private FileStream Lock()
    {
        Directory.CreateDirectory(MaintenanceScope.CheckPath(directory));
        return File.Open(MaintenanceScope.CheckPath(FileName + ".lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
    }

    public void Write(string category, string detail, string severity = "Info")
    {
        try
        {
            using var lease = Lock();
            var file = FileName;
            if (File.Exists(file) && new FileInfo(file).Length >= 512 * 1024)
                File.Move(file, MaintenanceScope.CheckPath(file + ".1"), true);
            File.AppendAllText(file, JsonSerializer.Serialize(new ActivityItem(DateTimeOffset.UtcNow, category, severity,
                detail[..Math.Min(detail.Length, 1024)])) + "\n");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Error = ex.Message;
            Console.Error.WriteLine("Activity log: " + ex.Message);
        }
    }

    public ActivityItem[] Read()
    {
        var items = new List<ActivityItem>();
        foreach (var file in new[] { MaintenanceScope.CheckPath(FileName + ".1"), FileName })
        {
            if (!File.Exists(file)) continue;
            if (new FileInfo(file).Length > 600 * 1024) throw new InvalidDataException("Activity log too large");
            using var reader = new StreamReader(File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            while (reader.ReadLine() is { } line)
            {
                try
                {
                    if (JsonSerializer.Deserialize<ActivityItem>(line) is { Category: not null, Severity: not null, Detail: not null } e)
                        items.Add(e);
                    else throw new JsonException();
                }
                catch (JsonException) { items.Add(new(DateTimeOffset.UtcNow, "Storage", "Error", "Invalid activity record")); }
            }
        }
        items.Reverse();
        return items.ToArray();
    }

    public void Clear()
    {
        using var lease = Lock();
        File.Delete(MaintenanceScope.CheckPath(FileName + ".1"));
        File.Delete(FileName);
    }
}
