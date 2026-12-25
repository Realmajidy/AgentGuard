using System.Text.Json;
using System.Text.Json.Serialization;
using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Filesystem;

namespace AgentGuard.Infrastructure.Storage;

public sealed record DailyUsage(DateOnly Day, long Runs, long Input, long Output);

public sealed record HookUsage(long Runs, long Input, long Output, DateTimeOffset LastUtc);
public sealed record EfficiencyTotals(int Version, long Runs, long Handoffs, Reduction Bytes, DailyUsage[]? Days = null, HookUsage? Codex = null, HookUsage? Antigravity = null)
{
    public static EfficiencyTotals Empty { get; } = new(1, 0, 0, default);
}

public sealed class EfficiencyStore(string root)
{
    private readonly string path = MaintenanceScope.CheckPath(Path.Combine(root, "efficiency.json"));

    public EfficiencyTotals Load()
    {
        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length is 0 or > 16384)
            {
                throw new InvalidDataException("Invalid efficiency ledger size.");
            }
            var totals = JsonSerializer.Deserialize(stream, LedgerJson.Default.EfficiencyTotals);
            if (totals is not { Version: 1, Runs: >= 0, Handoffs: >= 0 } ||
                totals.Days is { Length: > 30 } || totals.Days?.Any(d => d == null || d.Output < 0 || d.Input < d.Output || d.Runs < 0) == true ||
                totals.Bytes.InputBytes < totals.Bytes.OutputBytes || totals.Bytes.OutputBytes < 0 ||
                totals.Bytes.Repeated < 0 || totals.Bytes.Omitted < 0 || totals.Bytes.Bypassed < 0 ||
                !ValidHook(totals.Codex) || !ValidHook(totals.Antigravity))
            {
                throw new InvalidDataException("Invalid efficiency ledger. Existing data preserved.");
            }
            return totals;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return EfficiencyTotals.Empty;
        }
    }

    private static bool ValidHook(HookUsage? usage) =>
        usage == null || usage.Runs >= 0 && usage.Output >= 0 && usage.Input >= usage.Output;

    public async Task RecordAsync(Reduction? reduction, CancellationToken token, string? agent = null)
    {
        Directory.CreateDirectory(root);
        using var lease = await AcquireAsync(token);
        var current = Load();
        var updated = reduction.HasValue
            ? current with { Runs = checked(current.Runs + 1), Bytes = current.Bytes + reduction.Value }
            : current with { Handoffs = checked(current.Handoffs + 1) };
        if (reduction is { } sample)
        {
            HookUsage Next(HookUsage? old) => new(checked((old?.Runs ?? 0)+1),
                checked((old?.Input ?? 0)+sample.InputBytes), checked((old?.Output ?? 0)+sample.OutputBytes), DateTimeOffset.UtcNow);
            if (agent == "codex") updated = updated with { Codex = Next(current.Codex) };
            if (agent == "antigravity") updated = updated with { Antigravity = Next(current.Antigravity) };
            var today = DateOnly.FromDateTime(DateTime.Now);
            var days = (current.Days ?? []).Where(d => d.Day > today.AddDays(-30) && d.Day <= today).ToList();
            var previous = days.Find(d => d.Day == today) ?? new DailyUsage(today,0,0,0);
            days.RemoveAll(d => d.Day == today);
            days.Add(new(today,checked(previous.Runs+1),checked(previous.Input+sample.InputBytes),checked(previous.Output+sample.OutputBytes)));
            updated = updated with { Days = days.OrderBy(d => d.Day).ToArray() };
        }
        var temporary = path + "." + Guid.NewGuid().ToString("N");
        var ownsTemporary = true;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(stream, updated, LedgerJson.Default.EfficiencyTotals, token);
                await stream.FlushAsync(token);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path))
            {
                File.Replace(temporary, path, path + ".bak");
            }
            else
            {
                File.Move(temporary, path);
            }
            ownsTemporary = false;
        }
        finally
        {
            if (ownsTemporary) File.Delete(temporary);
        }
    }

    private async Task<FileStream> AcquireAsync(CancellationToken token)
    {
        var lockPath = MaintenanceScope.CheckPath(path + ".lock");
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return File.Open(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32 && attempt < 50)
            {
                await Task.Delay(20, token);
            }
        }
    }
}

[JsonSourceGenerationOptions(RespectRequiredConstructorParameters = true, IgnoreReadOnlyProperties = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(EfficiencyTotals))]
internal sealed partial class LedgerJson : JsonSerializerContext;
