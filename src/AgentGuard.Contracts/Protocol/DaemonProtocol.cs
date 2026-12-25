using System.Text.Json.Serialization;

namespace AgentGuard.Contracts.Protocol;

public static class DaemonProtocol
{
    public const int Version = 5;
    public const int MaxFrameBytes = 4096;
    public const int MaxResponseBytes = 262144;
    public const string Hello = "hello";
    public const string Ping = "ping";
    public const string Status = "status";
    public const string Disconnect = "disconnect";
    public const string Ok = "ok";
    public const string Error = "error";
}

public sealed record DaemonRequest(int Version, string Operation);

public sealed record DaemonResponse(int Version, string Kind, DaemonStatus? Status = null, string? Error = null);

public sealed record DaemonStatus(
    int ProcessId,
    string ApplicationVersion,
    DateTimeOffset StartedUtc,
    int StatusRefreshSeconds,
    string ConfigurationState,
    MonitoringSnapshot? Monitoring = null,
    StorageReport? Storage = null,
    AutomationStatus? Automation = null);

public sealed record AutomationStatus(string State, string[] Roots, string[] Projects, bool Partial,
    int Approved, string[] Results, bool Recovered, AlertInfo? LastAlert, string? Issue);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    RespectNullableAnnotations = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(DaemonRequest))]
[JsonSerializable(typeof(DaemonResponse))]
public sealed partial class DaemonJsonContext : JsonSerializerContext;
