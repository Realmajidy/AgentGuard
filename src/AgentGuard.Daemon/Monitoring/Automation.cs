using System.Text.Json;
using AgentGuard.Contracts.Protocol;
using AgentGuard.Core.Models;
using AgentGuard.Core.Monitoring;
using AgentGuard.Daemon.Hosting;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Ipc;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Infrastructure.Sqlite;

namespace AgentGuard.Daemon.Monitoring;

internal sealed class Automation : IAsyncDisposable
{
    private sealed record Journal(bool Running, AgentState State, string[] Results, AlertInfo? Alert);
    private readonly AgentLifecycle lifecycle;
    private readonly string statePath, operations;
    private readonly string[] roots;
    private readonly (string Action, string Path)[] jobs;
    private readonly bool configured;
    private readonly GuardianSettings preferences;
    private readonly bool recovered;
    private readonly ProjectWatcher projects;
    private Journal journal = new(false, AgentState.Idle, [], null);
    private string? issue;
    private Task<string[]>? batch;
    private CancellationTokenSource? cancel;
    private volatile AutomationStatus? status;
    public AutomationStatus? Status => status;

    private TimeSpan checkHooksAt;
    private readonly Func<bool> agentsActive;

    public Automation(string data, GuardianSettings settings, bool valid, Func<bool>? activity = null)
    {
        agentsActive = activity ?? MaintenanceCommands.Active;
        lifecycle = new(TimeSpan.FromSeconds(settings.ExitDebounceSeconds));
        configured = valid;
        preferences = settings;
        roots = valid ? settings.ProjectRoots ?? [] : [];
        projects = new(roots);
        jobs = (settings.AutoCheckpointDatabases ?? []).Select(path => ("checkpoint", path))
            .Concat((settings.AutoQuarantineLogs ?? []).Select(path => ("quarantine", path))).ToArray();
        operations = Path.Combine(data, "operations");
        statePath = Path.Combine(data, "state", $"automation-{LocalIpc.SessionId}.json");
        try
        {
            MaintenanceScope.CheckPath(statePath);
            Directory.CreateDirectory(Path.GetDirectoryName(statePath)!);
            if (File.Exists(statePath))
            {
                if (new FileInfo(statePath).Length > 65536) throw new InvalidDataException();
                journal = JsonSerializer.Deserialize<Journal>(File.ReadAllBytes(statePath)) ?? throw new InvalidDataException();
                if (journal.Results is not { Length: <= 16 }) throw new InvalidDataException();
                recovered = journal.Running;
            }
            if (File.Exists(MaintenanceScope.CheckPath(Path.Combine(operations, "auto-pending.json"))))
                issue = "PendingReview";
        }
        catch (Exception ex) when (Expected(ex)) { issue = "StateUnavailable"; }
    }

    private static bool Expected(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException
        or InvalidOperationException or ArgumentException or JsonException or System.ComponentModel.Win32Exception
        or Microsoft.Data.Sqlite.SqliteException or OverflowException or DllNotFoundException or EntryPointNotFoundException;

    public Task WatchAsync(TimeProvider clock, CancellationToken token) => projects.RunAsync(clock, token);

    private static bool Same(Journal first, Journal second) =>
        first.Running == second.Running && first.State == second.State && first.Alert == second.Alert &&
        first.Results.SequenceEqual(second.Results);

    private void Save(Journal value)
    {
        if (issue == "StateUnavailable" || Same(value, journal)) return;
        try
        {
            MaintenanceScope.CheckPath(statePath);
            var temp = statePath + "." + Guid.NewGuid().ToString("N");
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value);
                stream.Flush(true);
            }
            File.Move(temp, statePath, true);
            journal = value;
        }
        catch (Exception ex) when (Expected(ex)) { issue = "StateUnavailable"; }
    }

    public void Observe(MonitoringSnapshot sample, TimeSpan elapsed, CancellationToken token)
    {
        bool active = sample.TotalProcesses > 0;
        var results = journal.Results;
        bool failed = sample.Error != null;
        if (batch is { IsCompleted: true })
        {
            if (batch.IsCompletedSuccessfully)
            {
                results = batch.Result;
                failed |= results.Any(r => r.Contains("failed:", StringComparison.Ordinal));
            }
            else if (batch.IsCanceled) results = ["Cancelled"];
            else
            {
                var error = batch.Exception!.GetBaseException();
                results = ["Batch stopped · " + error.GetType().Name];
                issue = "BatchStopped";
            }
            batch = null;
            cancel!.Dispose();
            cancel = null;
        }

        bool safe = preferences.MonitoringEnabled && configured && issue == null && sample.Unavailable == 0 && !token.IsCancellationRequested;
        if (active || !safe || failed) cancel?.Cancel();
        var run = lifecycle.Tick(elapsed, active, safe, batch != null, failed);
        if (safe && !active && !failed && !preferences.PauseOptimization && lifecycle.State==AgentState.Idle &&
            preferences.HookProjects is { Length: >0 } approved && elapsed>=checkHooksAt && batch==null)
        {
            checkHooksAt=elapsed+TimeSpan.FromMinutes(5);
            if (!agentsActive())
            {
                var manager=new WorkspaceHooks(Path.GetDirectoryName(operations)!,typeof(Automation).Assembly.Location);
                foreach(var project in approved)
                {
                    if (token.IsCancellationRequested) break;
                    try { manager.Manage(project,"enable"); }
                    catch(Exception ex) when (Expected(ex)) { results=["Hook repair unavailable · "+project]; }
                }
            }
        }
        Save(new(true, lifecycle.State, results, sample.Alerts.FirstOrDefault() ?? journal.Alert));
        if (issue != null)
        {
            cancel?.Cancel();
            lifecycle.Tick(elapsed, active, false, batch != null);
        }
        else if (run && !preferences.PauseOptimization)
        {
            cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            var stop = cancel.Token;
            batch = Task.Run(() => Execute(stop), stop);
        }
        var inventory = projects.Current;
        status = new(lifecycle.State.ToString(), roots, inventory.Paths, inventory.Partial,
            jobs.Length, results, recovered, journal.Alert, issue ?? (!configured ? "Configuration" :
                sample.Unavailable > 0 ? "ProcessAccess" : null));
    }

    private string[] Execute(CancellationToken token)
    {
        if (jobs.Length == 0) return ["NoApprovedJobs"];
        var scope = new MaintenanceScope(operations, () => token.IsCancellationRequested || agentsActive());
        if (agentsActive() || token.IsCancellationRequested) return ["Cancelled"];
        using var shared = AgentGuard.Infrastructure.Windows.InstanceLease.TryAcquire("AgentGuard.Maintenance");
        if (shared is null) return ["MaintenanceBusy"];
        Directory.CreateDirectory(scope.Storage);
        using var lease = File.Open(MaintenanceScope.CheckPath(Path.Combine(scope.Storage, "writer.lock")),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        string pending = MaintenanceScope.CheckPath(Path.Combine(scope.Storage, "auto-pending.json"));
        var results = new List<string>();
        foreach (var (action, path) in jobs)
        {
            if (token.IsCancellationRequested || agentsActive())
            {
                results.Add("Cancelled");
                break;
            }
            scope.RequireSpace(0);
            if (File.Exists(pending)) throw new InvalidDataException("Review interrupted operation.");
            MaintenanceScope.Record(scope.Storage, "auto-pending", new { action, path, started = DateTimeOffset.UtcNow });
            try
            {
                string result;
                if (action == "checkpoint") result = new SqliteOptimizer(scope).Maintain(path, false, token);
                else
                {
                    MaintenanceScope.CheckPath(path);
                    var cleaner = new LogCleaner(scope, Path.GetDirectoryName(path)!, preferences.LogDays, preferences.MaxLogMb);
                    var item = cleaner.Preview().FirstOrDefault(c => c.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
                    result = item == null ? "Skipped" : cleaner.Quarantine(item);
                }
                results.Add($"{action} {Path.GetFileName(path)} · {result}");
            }
            catch (Exception ex) when (Expected(ex))
            {
                results.Add($"{action} {Path.GetFileName(path)} failed: {ex.GetType().Name}");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                results.Add("Cancelled");
                File.Delete(pending);
                break;
            }
            File.Delete(pending);
        }
        return results.ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        projects.Dispose();
        cancel?.Cancel();
        var results = journal.Results;
        if (batch != null)
        {
            try { results = await batch; }
            catch (OperationCanceledException) { results = ["Cancelled"]; }
            catch (Exception ex) when (Expected(ex)) { results = [ex.GetType().Name]; }
        }
        cancel?.Dispose();
        Save(journal with { Running = false, State = AgentState.Suspended, Results = results });
    }
}
