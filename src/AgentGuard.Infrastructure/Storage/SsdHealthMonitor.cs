using System.Management;
using System.Runtime.InteropServices;
using AgentGuard.Contracts.Protocol;

namespace AgentGuard.Infrastructure.Storage;

public interface IStorageQuery
{
    IReadOnlyList<Dictionary<string, string?>> Read(string scope, string table, string fields);
}

public sealed class StorageMetricsCollector : IStorageQuery
{
    public IReadOnlyList<Dictionary<string, string?>> Read(string scope, string table, string fields)
    {
        var result = new List<Dictionary<string, string?>>();
        var columns = fields.Split(',');
        using var search = new ManagementObjectSearcher(scope, $"SELECT {fields} FROM {table}");
        search.Options.Timeout = TimeSpan.FromSeconds(10);
        search.Options.Rewindable = false;
        using var rows = search.Get();
        foreach (ManagementBaseObject row in rows)
        {
            using (row)
            {
                result.Add(columns.ToDictionary(column => column, column => row[column]?.ToString()));
            }
        }
        return result;
    }
}
public sealed class SsdHealthMonitor(IStorageQuery query, Func<uint, NvmeHealth?>? probe = null,
    Func<uint, string, AtaAttributes?>? ataProbe = null, TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private const string Scope = @"root\Microsoft\Windows\Storage";
    private static long? Number(string? value) => long.TryParse(value, out var number) && number >= 0 ? number : null;
    private static bool ProviderFailure(Exception ex) =>
        ex is COMException or UnauthorizedAccessException or ManagementException or InvalidOperationException or ArgumentException or TimeoutException;

    private readonly Queue<DiskActivity> history = new();
    public StorageReport Read()
    {
        var report = ReadInventory();
        if (probe == null && ataProbe == null) return report;
        try
        {
            var now = time.GetUtcNow();
            foreach (var row in query.Read(@"root\cimv2", "Win32_PerfRawData_PerfDisk_PhysicalDisk",
                "Name,DiskReadBytesPersec,DiskWriteBytesPersec").Take(16))
            {
                if (row["Name"] is { Length: > 0 and < 64 } name && char.IsDigit(name[0]) &&
                    Number(row["DiskReadBytesPersec"]) is long read && Number(row["DiskWriteBytesPersec"]) is long written)
                    history.Enqueue(new(now, name, read, written));
            }
            while (history.Count > 64) history.Dequeue();
        }
        catch (Exception ex) when (ProviderFailure(ex)) { }
        return report with { Activity = history.ToArray() };
    }

    private StorageReport ReadInventory()
    {
        IReadOnlyList<Dictionary<string, string?>> disks;
        try
        {
            disks = query.Read(Scope, "MSFT_PhysicalDisk", "DeviceId,FriendlyName,Size,MediaType,HealthStatus,BusType");
        }
        catch (Exception ex) when (ProviderFailure(ex))
        {
            return Fallback();
        }
        if (disks.Count == 0)
        {
            return Fallback();
        }

        IReadOnlyList<Dictionary<string, string?>> counters = [];
        string? notice = null;
        try
        {
            counters = query.Read(Scope, "MSFT_StorageReliabilityCounter",
                "DeviceId,Temperature,Wear,PowerOnHours,ReadErrorsTotal,WriteErrorsTotal");
        }
        catch (Exception ex) when (ProviderFailure(ex))
        {
            notice = "SMART counters unavailable. Access or driver support may be limited.";
        }

        IReadOnlyList<Dictionary<string, string?>> physical = [];
        if (probe != null || ataProbe != null)
        {
            try { physical = query.Read(@"root\cimv2", "Win32_DiskDrive", "Index,Model"); }
            catch (Exception ex) when (ProviderFailure(ex)) { /* Keep Windows inventory. */ }
        }
        var drives = new List<DiskInfo>();
        foreach (var disk in disks)
        {
            var id = disk["DeviceId"];
            var matches = counters.Where(c => id != null && c["DeviceId"] == id).Take(2).ToArray();
            var counter = matches.Length == 1 ? matches[0] : null;
            var media = disk["MediaType"] switch { "3" => "HDD", "4" => "SSD", "5" => "SCM", _ => "Unknown" };
            var health = disk["HealthStatus"] switch { "0" => "Healthy", "1" => "Warning", "2" => "Unhealthy", _ => "Unknown" };
            var temp = Number(counter?["Temperature"]);
            var wear = Number(counter?["Wear"]);
            var matched = uint.TryParse(id, out var index) &&
                physical.Any(p => p["Index"] == id && !string.IsNullOrWhiteSpace(p["Model"]) &&
                    string.Equals(p["Model"]?.Trim(), disk["FriendlyName"]?.Trim(), StringComparison.OrdinalIgnoreCase));
            var native = matched && disk.GetValueOrDefault("BusType") == "17" ? probe?.Invoke(index) : null;
            var ata = matched && media == "HDD" && disk.GetValueOrDefault("BusType") is "11" or "3"
                ? ataProbe?.Invoke(index, disk["FriendlyName"]!) : null;
            if (ata?.PredictedFailure == true) health = "Unhealthy";
            else if ((ata?.Pending > 0 || ata?.Uncorrectable > 0) && health == "Healthy") health = "Warning";
            if (native?.Warning > 0 && health != "Unhealthy") health = "Warning";
            drives.Add(new(disk["FriendlyName"] ?? "Unknown drive", Number(disk["Size"]), media, health,
                native?.Celsius ?? ata?.Celsius ?? (temp is > 0 and < 255 ? (int)temp : null), native?.Used ?? (wear is <= 100 ? (int)wear : null),
                native?.Hours ?? ata?.Hours ?? Number(counter?["PowerOnHours"]), Number(counter?["ReadErrorsTotal"]), Number(counter?["WriteErrorsTotal"]),
                ata != null ? "ATA SMART + Windows" : native != null ? "NVMe SMART + Windows" : counter == null ? "MSFT_PhysicalDisk" : "MSFT_PhysicalDisk + MSFT_StorageReliabilityCounter",
                native?.WrittenBytes, native?.MediaErrors, native?.Warning, ata));
        }
        var limited = drives.Where(d => d.Source == "MSFT_PhysicalDisk").Select(d => d.Model).ToArray();
        return new(drives.ToArray(), limited.Length == 0 ? null :
            (notice ?? "SMART unavailable.") + " " + string.Join(", ", limited));
    }

    private StorageReport Fallback()
    {
        try
        {
            var disks = query.Read(@"root\cimv2", "Win32_DiskDrive", "Model,Size,Status,Index");
            return new(disks.Select(d =>
            {
                var native = uint.TryParse(d.GetValueOrDefault("Index"), out var index) ? probe?.Invoke(index) : null;
                return new DiskInfo(d["Model"] ?? "Unknown drive", Number(d["Size"]), native == null ? "Unknown" : "NVMe",
                    native?.Warning > 0 ? "Warning" : d["Status"] ?? "Unknown", native?.Celsius, native?.Used,
                    native?.Hours, null, null, native == null ? "Win32_DiskDrive" : "Win32_DiskDrive + NVMe SMART",
                    native?.WrittenBytes, native?.MediaErrors, native?.Warning);
            }).ToArray(), "Storage provider unavailable. Showing Windows disk inventory and supported NVMe data.");
        }
        catch (Exception ex) when (ProviderFailure(ex))
        {
            return new([], "Windows disk inventory unavailable.");
        }
    }
}
