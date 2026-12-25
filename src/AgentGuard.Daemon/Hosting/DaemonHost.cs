using AgentGuard.Contracts.Protocol;
using AgentGuard.Core.Monitoring;
using AgentGuard.Daemon.Monitoring;
using AgentGuard.Infrastructure.Windows;
using AgentGuard.Integrations;
using AgentGuard.Infrastructure.Ipc;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Infrastructure.Storage;

namespace AgentGuard.Daemon.Hosting;

internal sealed class DaemonHost(JsonSettingsStore settings, RollingLog log, TimeProvider timeProvider, string data)
{
    public async Task RunAsync(CancellationToken token)
    {
        Directory.CreateDirectory(data);
        using var changes = new FileSystemWatcher(data, "settings.json");
        using var signal = new SemaphoreSlim(0, 1);
        void Reload(object sender, FileSystemEventArgs args)
        {
            try { signal.Release(); } catch (Exception ex) when (ex is SemaphoreFullException or ObjectDisposedException) { }
        }
        changes.Created += Reload;
        changes.Changed += Reload;
        changes.Renamed += Reload;
        changes.Deleted += Reload;
        changes.EnableRaisingEvents = true;
        while (!token.IsCancellationRequested)
        {
            using var cycle = CancellationTokenSource.CreateLinkedTokenSource(token);
            var work = RunCycleAsync(cycle.Token);
            var reload = signal.WaitAsync(cycle.Token);
            var first = await Task.WhenAny(work, reload);
            await cycle.CancelAsync();
            try { await work; }
            catch (OperationCanceledException) when (cycle.IsCancellationRequested) { }
            catch (Exception) when (!token.IsCancellationRequested)
            {
                // A worker failed unexpectedly. Log, pause briefly and rebuild the cycle.
                await Task.Delay(TimeSpan.FromSeconds(1), token);
                continue;
            }
            if (first == work || token.IsCancellationRequested) break;
            await Task.Delay(350, token);
            while (signal.Wait(0, token)) { }
        }
    }

    private async Task RunCycleAsync(CancellationToken token)
    {
        var configuration = await settings.LoadAsync(token).ConfigureAwait(false);
        switch (configuration.State)
        {
            case SettingsState.Recovered:
                Record(LifecycleEvent.ConfigurationRecovered);
                break;
            case SettingsState.Unavailable:
                Record(LifecycleEvent.ConfigurationUnavailable);
                break;
        }

        var version = typeof(DaemonHost).Assembly.GetName().Version!.ToString(3);
        var status = new DaemonStatus(Environment.ProcessId, version, timeProvider.GetUtcNow(),
            configuration.Settings.StatusRefreshSeconds, configuration.State.ToString());
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        await using var automation = new Automation(data, configuration.Settings,
            configuration.State is SettingsState.Loaded or SettingsState.Defaults);
        // Session counters, alerts and disk history survive settings reloads.
        var started = timeProvider.GetTimestamp();
        var io = new ProcessIoMonitor();
        var storageMonitor = new SsdHealthMonitor(new StorageMetricsCollector(), NvmeHealth.Read, AtaSmart.Read, timeProvider);
        var monitoring = new MonitoringService(configuration.Settings, timeProvider,
            new ProcessTreeMonitor(LocalIpc.SessionId), storageMonitor,
            new AgentDetector(), automation, new ActivityLog(data), io, started);
        var watch = Task.Run(async () =>
        {
            if (configuration.Settings.MonitoringEnabled) await automation.WatchAsync(timeProvider, lifetime.Token);
            await Task.Delay(Timeout.Infinite, lifetime.Token);
        }, lifetime.Token);
        var server = new DaemonPipeServer(LocalIpc.PipeName, () => monitoring.Current(status));
        var run = server.RunAsync(lifetime.Token);
        var sampling = Task.Run(() => monitoring.RunAsync(lifetime.Token), lifetime.Token);
        var inventory = Task.Run(() => monitoring.PollStorageAsync(lifetime.Token), lifetime.Token);
        if (!run.IsCompleted)
        {
            Record(LifecycleEvent.Started);
        }

        var finished = await Task.WhenAny(run, sampling, inventory, watch).ConfigureAwait(false);
        await lifetime.CancelAsync();
        Exception? failure = null;
        try
        {
            await Task.WhenAll(run, sampling, inventory, watch).WaitAsync(TimeSpan.FromSeconds(3), CancellationToken.None);
        }
        catch (TimeoutException)
        {
            Console.Error.WriteLine("A background worker is still busy during shutdown.");
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown through the host or cycle token.
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        if (failure != null)
        {
            Record(LifecycleEvent.DaemonFailed);
            Console.Error.WriteLine($"A background worker stopped ({failure.GetType().Name}). Rebuilding the monitoring cycle.");
            throw new InvalidOperationException("A background worker stopped unexpectedly.", failure);
        }
        Record(LifecycleEvent.Stopped);
    }

    private void Record(LifecycleEvent entry)
    {
        try
        {
            log.Write(entry);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Unable to write daemon log ({ex.GetType().Name}).");
        }
    }
}
