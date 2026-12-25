namespace AgentGuard.Core.Monitoring;

public readonly record struct ProcessKey(int Pid, long CreationTime);
public sealed record ProcessSample(ProcessKey Key, int ParentId, string Agent, string Name, string Path,
    ulong Reads, ulong Writes, long? CpuTicks = null, long? WorkingSet = null);
public sealed record ProcessRate(ProcessSample Sample, ulong? Delta, double? Rate, ulong SessionBytes, double? CpuPercent = null);
public sealed record WriteAlert(ProcessSample Sample, double Rate, double Seconds, DateTimeOffset Detected);
public sealed record Activity(ProcessRate[] Processes, ulong SessionWrites, ulong SessionReads,
    WriteAlert[] Alerts, long AlertCount);

public sealed class ProcessIoMonitor
{
    private sealed record Previous(ProcessRate Row, TimeSpan At, TimeSpan Sustained, TimeSpan? LastAlert);
    private Dictionary<ProcessKey, Previous> previous = [];
    private readonly Queue<WriteAlert> recent = new();
    private ulong writes;
    private ulong reads;
    private long alertCount;

    public Activity Observe(IEnumerable<ProcessSample> samples, TimeSpan now, DateTimeOffset utc,
        Models.GuardianSettings settings)
    {
        var next = new Dictionary<ProcessKey, Previous>();
        foreach (var sample in samples)
        {
            previous.TryGetValue(sample.Key, out var old);
            ulong? delta = null;
            double? rate = null, cpu = null;
            var sustained = TimeSpan.Zero;
            var lastAlert = old?.LastAlert;
            var total = old?.Row.SessionBytes ?? 0;
            if (old != null && now > old.At)
            {
                var elapsed = now - old.At;
                var baseline = old.Row.Sample;
                if (baseline.CpuTicks is long first && sample.CpuTicks is long last && last >= first)
                    cpu = Math.Min(100, (last-first) * 100.0 / elapsed.Ticks / Environment.ProcessorCount);
                if (sample.Reads >= baseline.Reads)
                {
                    reads += sample.Reads - baseline.Reads;
                }
                if (sample.Writes >= baseline.Writes)
                {
                    delta = sample.Writes - baseline.Writes;
                    writes += delta.Value;
                    total += delta.Value;
                    rate = delta.Value / 1_000_000d / elapsed.TotalMinutes;
                    if (rate > settings.AlertMbPerMinute && elapsed.TotalSeconds <= settings.SampleSeconds * 2)
                    {
                        sustained = old.Sustained + elapsed;
                        if (sustained.TotalSeconds >= settings.SustainedSeconds &&
                            (lastAlert == null || (now - lastAlert.Value).TotalSeconds >= settings.CooldownSeconds))
                        {
                            recent.Enqueue(new(sample, rate.Value, sustained.TotalSeconds, utc));
                            if (recent.Count > 8)
                            {
                                recent.Dequeue();
                            }
                            lastAlert = now;
                            alertCount++;
                        }
                    }
                }
            }

            next[sample.Key] = new(new(sample, delta, rate, total, cpu), now, sustained, lastAlert);
        }

        previous = next;
        return new(next.Values.Select(item => item.Row).ToArray(), writes, reads, recent.Reverse().ToArray(), alertCount);
    }
}
