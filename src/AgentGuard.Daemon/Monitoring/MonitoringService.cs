using System.ComponentModel;
using AgentGuard.Contracts.Protocol;
using AgentGuard.Core.Models;
using AgentGuard.Core.Monitoring;
using AgentGuard.Infrastructure.Storage;
using AgentGuard.Infrastructure.Windows;
using AgentGuard.Integrations;

namespace AgentGuard.Daemon.Monitoring;

internal sealed class MonitoringService(GuardianSettings settings, TimeProvider clock, ProcessTreeMonitor tree,
    SsdHealthMonitor storage, AgentDetector detector, Automation automation, AgentGuard.Infrastructure.Logging.ActivityLog events,
    ProcessIoMonitor? ioMonitor = null, long? startedAt = null)
{
    private readonly ProcessIoMonitor io = ioMonitor ?? new();
    private volatile MonitoringSnapshot? snapshot;
    private volatile StorageReport? drives;
    private AgentInfo[] agents = [];
    private readonly long started = startedAt ?? clock.GetTimestamp();
    private TimeSpan nextDiscovery;

    public DaemonStatus Current(DaemonStatus basis) => basis with { Monitoring = snapshot, Storage = drives, Automation = automation.Status };

    public async Task PollStorageAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5), clock);
        do
        {
            if (settings.MonitoringEnabled)
            {
                try
                {
                    var report = storage.Read();
                    foreach (var disk in report.Drives.Where(d => d.Health is "Unhealthy" or "Warning" || d.CriticalWarning > 0))
                        events.Write("Storage", disk.Model + " " + disk.Health, "Warning");
                    drives = report;
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    events.Write("Storage", $"Storage inventory unavailable ({ex.GetType().Name}). Retrying.", "Error");
                }
            }
        } while (await timer.WaitForNextTickAsync(token));
    }

    public async Task RunAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.SampleSeconds), clock);
        do
        {
            if (!settings.MonitoringEnabled)
            {
                try
                {
                    automation.Observe(new(clock.GetUtcNow(), [], [], 0, 0, null, 0, 0, [], 0, null), TimeSpan.Zero, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    events.Write("Monitoring", $"Sampling paused ({ex.GetType().Name})", "Error");
                }
                continue;
            }

            try
            {
                var (samples, unavailable) = tree.Capture(
                    name => detector.Adapters.Any(a => a.Candidate(name)),
                    path => detector.Adapters.FirstOrDefault(a => a.Matches(path) ||
                        agents.Any(info => info.Name == a.Name && a.Candidate(Path.GetFileNameWithoutExtension(path)) &&
                            string.Equals(info.Cli, path, StringComparison.OrdinalIgnoreCase)))?.Name);
                var elapsed = clock.GetElapsedTime(started);
                var utc = clock.GetUtcNow();
                var activity = io.Observe(samples, elapsed, utc, settings);
                if (elapsed >= nextDiscovery)
                {
                    agents = detector.Adapters.Select(adapter => Discover(adapter, samples)).ToArray();
                    nextDiscovery = elapsed + TimeSpan.FromMinutes(5);
                }

                var ordered = activity.Processes.OrderByDescending(row => row.Rate).ToArray();
                var rows = ordered.Take(32).Select(row =>
                {
                    var sample = row.Sample;
                    return new ProcessInfo(sample.Key.Pid, sample.ParentId, sample.Key.CreationTime, sample.Name,
                        sample.Agent, sample.Path, sample.Reads, sample.Writes, row.Delta, row.Rate, row.SessionBytes, row.CpuPercent, sample.WorkingSet);
                }).ToArray();
                var alerts = activity.Alerts.Select(a => new AlertInfo(a.Sample.Agent, a.Sample.Key.Pid, a.Sample.Name,
                    a.Sample.Path, a.Rate, a.Seconds, a.Detected)).ToArray();
                var currentAgents = agents.Select(agent => agent with
                {
                    RunningCount = samples.Count(sample => sample.Agent == agent.Name)
                }).ToArray();
                if (snapshot?.TotalProcesses != ordered.Length)
                    events.Write("Process", $"Active processes · {ordered.Length}");
                if (activity.AlertCount > (snapshot?.AlertCount ?? 0) && alerts.Length > 0)
                    events.Write("Process", $"{alerts[0].Agent} · {alerts[0].MbPerMinute:N2} MB/min", "Warning");
                snapshot = new(utc, currentAgents, rows, ordered.Length, unavailable,
                    ordered.Length == 0 || ordered.All(row => row.Rate == null) ? null : ordered.Sum(row => row.Rate ?? 0),
                    activity.SessionWrites, activity.SessionReads, alerts, activity.AlertCount, null);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                snapshot = new(clock.GetUtcNow(), agents, [], 0, 0, null, 0, 0, [], snapshot?.AlertCount ?? 0,
                    $"Process inventory unavailable ({ex.GetType().Name}). Retrying.");
                events.Write("Monitoring", snapshot.Error!, "Error");
            }

            try
            {
                var previous = automation.Status;
                automation.Observe(snapshot, clock.GetElapsedTime(started), token);
                if (automation.Status is { } state)
                {
                    if (previous == null && state.Recovered) events.Write("Recovery", "Interrupted session");
                    if (state.State != previous?.State || state.Issue != previous?.Issue)
                        events.Write("Monitoring", state.State + " " + state.Issue, state.Issue != null || state.State == "Error" ? "Error" : "Info");
                    if (previous != null && previous.Results != state.Results)
                        foreach (var result in state.Results) events.Write("Optimization", result, result.Contains("failed:") ? "Error" : "Info");
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                events.Write("Monitoring", $"Lifecycle update unavailable ({ex.GetType().Name})", "Error");
            }
        } while (await timer.WaitForNextTickAsync(token));
    }

    private static AgentInfo Discover(IAgentAdapter adapter, List<ProcessSample> samples)
    {
        var item = adapter.Discover(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AgentDetector.FindCli(adapter.Command),
            samples.FirstOrDefault(s => s.Agent == adapter.Name)?.Path);
        return new(item.Agent, item.Executable, item.Version, item.Cli, item.Home, item.Locations,
            item.WalFiles, item.ShmFiles, item.WalBytes);
    }
}
