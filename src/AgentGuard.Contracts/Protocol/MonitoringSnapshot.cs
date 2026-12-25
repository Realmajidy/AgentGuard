namespace AgentGuard.Contracts.Protocol;

public sealed record AgentInfo(string Name, string? Executable, string? Version, string? Cli,
    string? Home, string[] Locations, int? WalFiles, int? ShmFiles, long? WalBytes, int RunningCount = 0);

public sealed record AtaAttributes(bool PredictedFailure, int? Celsius, long? Hours, long? Reallocated,
    long? Pending, long? Uncorrectable, long? CrcErrors);

public sealed record DiskInfo(string Model, long? Capacity, string Media, string Health, int? Temperature,
    int? Wear, long? Hours, long? ReadErrors, long? WriteErrors, string Source,
    long? HostWriteBytes = null, long? MediaErrors = null, int? CriticalWarning = null, AtaAttributes? Ata = null);
public sealed record DiskActivity(DateTimeOffset Sampled, string Volume, long ReadBytes, long WrittenBytes);
public sealed record StorageReport(DiskInfo[] Drives, string? Notice, DiskActivity[]? Activity = null);

public sealed record ProcessInfo(int Pid, int ParentId, long Created, string Name, string Agent, string Path,
    ulong Reads, ulong Writes, ulong? Delta, double? MbPerMinute, ulong SessionBytes, double? CpuPercent = null, long? WorkingSet = null);
public sealed record AlertInfo(string Agent, int Pid, string Name, string Path, double MbPerMinute,
    double Duration, DateTimeOffset Detected);
public sealed record MonitoringSnapshot(DateTimeOffset Sampled, AgentInfo[] Agents, ProcessInfo[] Processes,
    int TotalProcesses, int Unavailable, double? MbPerMinute, ulong SessionWrites, ulong SessionReads,
    AlertInfo[] Alerts, long AlertCount, string? Error);
