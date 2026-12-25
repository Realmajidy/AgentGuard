using AgentGuard.Core.Models;
using AgentGuard.Infrastructure.Storage;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Infrastructure.Filesystem;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using System.Diagnostics;
using System.Text.Json;

namespace AgentGuard.UI;

public sealed partial class MainWindow
{
    private GuardianSettings preferences = GuardianSettings.Defaults;
    private TrayIcon? tray;
    private bool quitting, saving, running;
    private string? uiError, lastNotification;
    private DateTimeOffset refreshAt;
    private string? recent;
    private string DataRoot => MaintenanceScope.CheckPath(Environment.GetEnvironmentVariable("AGENTGUARD_DATA_ROOT") ??
        Path.Combine(Path.GetDirectoryName(DaemonExecutable())!, "data"));
    private string StateName => current?.Automation?.State ?? "Offline";

    private void ApplyPreferences()
    {
        Shell.RequestedTheme = preferences.Theme switch
        {
            "Light" => ElementTheme.Light, "System" => ElementTheme.Default, _ => ElementTheme.Dark
        };
        Shell.Background = Gray(30);

        AppWindow.TitleBar.BackgroundColor = AppWindow.TitleBar.ButtonBackgroundColor = Gray(30).Color;
        AppWindow.TitleBar.ForegroundColor = AppWindow.TitleBar.ButtonForegroundColor = Gray(240).Color;
        Details.Children.Clear();
        cardsKey = "";
        BuildNavigation();
        if (preferences.Tray)
        {
            tray ??= new(WinRT.Interop.WindowNative.GetWindowHandle(this), () =>
            [
                "Open AgentGuard", "Automation" + " · " + StateName,
                preferences.MonitoringEnabled ? "Disable monitoring" : "Enable monitoring",
                preferences.PauseOptimization ? "Resume optimization" : "Pause optimization",
                "Settings", "Exit dashboard"
            ], id => DispatcherQueue.TryEnqueue(() => TrayCommand(id)));
        }
        else { tray?.Dispose(); tray = null; }
        Refresh();
    }

    internal void Reveal() => TrayCommand(1);

    private async void TrayCommand(int id)
    {
        try
        {
            if (id == 6) { quitting = true; Close(); return; }
            if (id is 3 or 4)
            {
                if (!await Save(id == 3 ? preferences with { MonitoringEnabled = !preferences.MonitoringEnabled }
                    : preferences with { PauseOptimization = !preferences.PauseOptimization })) { AppWindow.Show(); Activate(); }
                if (page == "settings") BuildTools();
                return;
            }
            AppWindow.Show();
            if (AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p && p.State == Microsoft.UI.Windowing.OverlappedPresenterState.Minimized)
                p.Restore();
            Activate();
            Navigate(id == 5 ? "settings" : id == 2 ? "automation" : "home");
        }
        catch (Exception ex)
        {
            uiError = ex.Message;
        }
    }

    private DateTime lastLogUpdate;
    private ActivityItem[] cachedEvents = [];

    private async Task RefreshExtras()
    {
        if (!ready || DateTimeOffset.UtcNow < refreshAt) return;
        refreshAt = DateTimeOffset.UtcNow.AddSeconds(30);
        try
        {
            var directory = DataRoot;
            var extra = await Task.Run(() =>
            {
                var root = Path.GetPathRoot(directory)!;
                var info = new DriveInfo(root);
                var modified = File.GetLastWriteTimeUtc(MaintenanceScope.CheckPath(Path.Combine(directory, "activity.jsonl")));
                if (modified != lastLogUpdate)
                {
                    cachedEvents = new ActivityLog(directory).Read();
                    lastLogUpdate = modified;
                }
                var items = cachedEvents;
                return (stats: new EfficiencyStore(directory).Load(), items, info.AvailableFreeSpace, info.TotalSize, root: root.TrimEnd('\\'));
            });
            totals = extra.stats;
            RefreshHookStats();
            var entry = extra.items.FirstOrDefault(e => e.Category != "Monitoring");
            recent = entry?.Detail;
            volume = $"{extra.root}   ·   {(extra.TotalSize-extra.AvailableFreeSpace)/1e9:N1} / {extra.TotalSize/1e9:N1} GB";
            if (page == "activity") activityItems = extra.items;
        }
        catch (Exception ex) { uiError = ex.Message; }
    }

    private string? BlockReason()
    {
        if (running || saving) return "Operation in progress";
        if (!preferences.MonitoringEnabled || current?.Monitoring is not { Error: null, Unavailable: 0 } m)
            return "Full monitoring unavailable";
        if (m.TotalProcesses > 0) return "Close active agents to unlock maintenance.";
        if (current.Automation is not { State:"Idle", Issue:null } auto) return StateName;
        if (auto.Approved == 0) return "Approve files in Settings first";
        if (current.Storage is not { Drives.Length: > 0 } || current.Storage.Drives.Any(d => d.Health == "Unhealthy" || d.CriticalWarning > 0) != false)
            return "Check disk health";
        return null;
    }

    private void UpdateProtection()
    {
        var blocked = BlockReason();
        if (page == "home" && !preferences.MonitoringEnabled)
            Description.Text = "Monitoring paused. Enable it from Settings.";
        Optimize.Content = "Run maintenance";
        Optimize.IsEnabled = blocked == null;
        Eligibility.Text = blocked ?? "Approved files only";
        Protection.Text = preferences.PauseOptimization ? "Automatic optimization paused" : "Maintenance  ·  " + (StateName switch { "AgentActive"=>"Waiting for agents to exit","ExitingDebounce"=>"Checking for restarts",_=>StateName });
        var warning = current?.Storage?.Drives.FirstOrDefault(d => d.Health is "Warning" or "Unhealthy" || d.CriticalWarning > 0);
        var alert = current?.Monitoring?.Alerts.FirstOrDefault();
        string? text = warning?.Model ?? (alert != null && DateTimeOffset.UtcNow-alert.Detected < TimeSpan.FromMinutes(1)
            ? alert.Agent + " " + Rate(alert.MbPerMinute) : null);
        uint color = text != null || StateName == "Error" ? 0x111111u : StateName switch
        {
            "AgentActive" => 0x545454u, "Optimizing" or "ExitingDebounce" => 0x707070u,
            "Idle" => 0x383838u, _ => 0x828282u
        };
        tray?.Update(color, "AgentGuard · " + StateName, preferences.Notifications && lastNotification != text ? text : null);
        lastNotification = text;
    }

    private async Task<bool> Save(GuardianSettings next)
    {
        if (saving) return false;
        saving = true;
        try
        {
            if (!next.IsValid) throw new InvalidDataException("Invalid settings or paths");
            foreach (var path in (next.ProjectRoots ?? []).Concat(next.HookProjects ?? []).Concat(next.AutoCheckpointDatabases ?? []).Concat(next.AutoQuarantineLogs ?? []))
                MaintenanceScope.CheckPath(path);
            var store = new JsonSettingsStore(DataRoot);
            var before = await store.LoadAsync(lifetime.Token);
            if (before.State is SettingsState.Unavailable or SettingsState.Recovered ||
                JsonSerializer.Serialize(before.Settings) != JsonSerializer.Serialize(preferences))
                throw new InvalidDataException("Settings changed or damaged. Reopen dashboard.");
            await store.SaveAsync(next, lifetime.Token);
            preferences = next;
            uiError = null;
            ApplyPreferences();
            Log("Configuration", "Settings saved");
            Outcome.Text = "Saved. Monitoring will reload.";
            return true;
        }
        catch (Exception ex) { uiError = Outcome.Text = ex.Message; return false; }
        finally { saving = false; }
    }

    private void Log(string category, string detail, string severity = "Info")
    {
        var log = new ActivityLog(DataRoot);
        log.Write(category, detail, severity);
        if (log.Error != null) uiError = log.Error;
        refreshAt = default;
    }

    private async Task<bool> Confirm(string text)
    {
        var dialog = new ContentDialog { XamlRoot = Shell.XamlRoot, Title = "AgentGuard", Content = text,
            PrimaryButtonText = "Confirm", CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close, RequestedTheme = Shell.ActualTheme };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async void OptimizeClick(object sender, RoutedEventArgs args)
    {
        try
        {
            var jobs = (preferences.AutoCheckpointDatabases ?? []).Select(p => new[] { "checkpoint", p })
                .Concat((preferences.AutoQuarantineLogs ?? []).Select(p => new[] { "quarantine", p })).ToArray();
            if (BlockReason() != null || !await Confirm(string.Join("\n", jobs.Select(j => string.Join("  ", j))))) return;
            foreach (var job in jobs)
            {
                if (BlockReason() is { } stop) { uiError = stop; break; }
                if (!await Command("Optimization", [..job, "--apply"])) break;
            }
            Navigate("activity");
        }
        catch (Exception ex) { uiError = ex.Message; }
    }

    private async Task<bool> Command(string category, string[] args)
    {
        if (running) return false;
        running = true;
        UpdateProtection();
        Outcome.Text = "Working…";
        try
        {
            var info = new ProcessStartInfo(DaemonExecutable()) { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true };
            info.Environment["AGENTGUARD_DATA_ROOT"] = DataRoot;
            foreach (var a in args) info.ArgumentList.Add(a);
            using var child = Process.Start(info) ?? throw new IOException("Launch failed");
            var output = child.StandardOutput.ReadToEndAsync();
            var error = child.StandardError.ReadToEndAsync();
            await child.WaitForExitAsync();
            var detail = (await output + "\n" + await error).Trim();
            Outcome.Text = detail;
            Log(category, args[0] + " · " + detail, child.ExitCode == 0 ? "Info" : "Error");
            return child.ExitCode == 0;
        }
        catch (Exception ex) { Outcome.Text = ex.Message; Log(category, ex.Message, "Error"); return false; }
        finally { running = false; UpdateProtection(); }
    }
}
