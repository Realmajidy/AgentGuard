using System.Text.Json.Serialization;

namespace AgentGuard.Core.Models;

[method: JsonConstructor]
public sealed record GuardianSettings(int SchemaVersion, int StatusRefreshSeconds = 5, int SampleSeconds = 5,
    int AlertMbPerMinute = 100, int SustainedSeconds = 10, int CooldownSeconds = 300, int ExitDebounceSeconds = 5,
    string[]? ProjectRoots = null, string[]? AutoCheckpointDatabases = null, string[]? AutoQuarantineLogs = null,
    bool MonitoringEnabled = true, bool PauseOptimization = false, bool Tray = true,
    bool StartMinimized = false, bool Notifications = true, string Theme = "Dark",
    int LogDays = 7, int MaxLogMb = 25, int TokenLines = 200, bool RecordEfficiency = true,
    bool BackupSettings = true, string? Profile = null, int? TokenTail = null, decimal? PricePerMillion = null,
    bool SetupComplete = false, string[]? HookProjects = null)
{
    public const int CurrentSchema = 1;
    public const int DefaultRefreshSeconds = 5;
    public GuardianSettings() : this(0) { }

    private static bool ValidPaths(string[]? paths) => paths == null || paths.Length <= 8 &&
        paths.All(p => LocalPathPolicy.IsValid(p)) &&
        paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() == paths.Length;

    public static GuardianSettings Defaults { get; } = new() { SchemaVersion = CurrentSchema };

    [JsonIgnore]
    public bool IsValid => SchemaVersion == CurrentSchema && StatusRefreshSeconds is >= 2 and <= 60 &&
        SampleSeconds is >= 1 and <= 60 && AlertMbPerMinute is >= 1 and <= 1000000 &&
        SustainedSeconds is >= 1 and <= 3600 && CooldownSeconds is >= 1 and <= 86400 &&
        Profile is null or "Conservative" or "Balanced" or "Aggressive" or "Custom" &&
        (TokenTail == null || TokenTail >= 0 && TokenTail <= TokenLines) &&
        PricePerMillion is null or > 0 and <= 100000 && Theme is "Dark" or "Light" or "System" && LogDays is >= 1 and <= 365 &&
        MaxLogMb is >= 1 and <= 4096 && TokenLines is >= 10 and <= 5000 && ExitDebounceSeconds is >= 1 and <= 3600 && ValidPaths(ProjectRoots) && ValidPaths(HookProjects) &&
        ValidPaths(AutoCheckpointDatabases) && ValidPaths(AutoQuarantineLogs);
}
