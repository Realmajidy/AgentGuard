using System.Diagnostics;
using System.Text.Json;
using AgentGuard.Contracts.Protocol;
using AgentGuard.Infrastructure.Ipc;
using AgentGuard.Infrastructure.Storage;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace AgentGuard.UI;

public sealed partial class MainWindow : Window
{
    private readonly DaemonPipeClient client;
    private readonly CancellationTokenSource lifetime = new();
    private Task? statusUpdates;
    private DaemonStatus? current;
    private string? connectionError;
    private bool connecting = true;

    private bool compact;
    private bool narrow;
    private bool ready;
    private string page = "home";
    private string? agentFilter;
    private EfficiencyTotals? totals;

    private bool starting;
    private bool launchMonitor = Environment.GetCommandLineArgs().Contains("--monitor");

    public MainWindow(DaemonPipeClient client)
    {
        this.client = client;
        InitializeComponent();
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min(1540, (int)(area.Width * 0.94));
        var height = Math.Min(1120, (int)(area.Height * 0.94));
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
        var chrome = ColorHelper.FromArgb(255, 30, 30, 30);
        AppWindow.TitleBar.BackgroundColor = chrome;
        AppWindow.TitleBar.ButtonBackgroundColor = chrome;
        AppWindow.TitleBar.ForegroundColor = Colors.White;
        AppWindow.TitleBar.ButtonForegroundColor = Colors.White;
        Closed += OnClosed;
        AppWindow.Closing += (_, e) =>
        {
            if (!quitting && tray?.Visible == true)
            {
                e.Cancel = true;
                AppWindow.Hide();
            }
        };
        ready = true;
        ConfigureShell();
    }



    internal async void StartStatusUpdates()
    {
        try
        {
            var loaded = await new JsonSettingsStore(DataRoot).LoadAsync(lifetime.Token);
            preferences = loaded.Settings;
            ApplyPreferences();
            if (preferences.StartMinimized && tray?.Visible == true) AppWindow.Hide();
            if (ready)
            {
                statusUpdates ??= MonitorConnectionAsync(lifetime.Token);
                if (!preferences.SetupComplete && !Environment.GetCommandLineArgs().Contains("--monitor")) Navigate("welcome");
            }
        }
        catch (Exception ex)
        {
            uiError = ex.Message;
            try { Refresh(); } catch { /* Keep startup failures visible without crashing. */ }
        }
    }

    private async void OnClosed(object sender, WindowEventArgs args)
    {
        ready = false;
        try
        {
            tray?.Dispose();
            lifetime.Cancel();
            if (statusUpdates != null)
            {
                await statusUpdates;
            }
        }
        catch (Exception ex)
        {
            uiError = ex.Message;
        }
        finally
        {
            lifetime.Dispose();
        }
    }

    private async Task MonitorConnectionAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var status = await client.FetchStatusAsync(token);
                    token.ThrowIfCancellationRequested();
                    if (current?.StartedUtc != status.StartedUtc)
                    {
                        history.Clear();
                    }
                    current = status;
                    connectionError = null;
                    AddSample(status.Monitoring);
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or
                    UnauthorizedAccessException or NotSupportedException or JsonException)
                {
                    token.ThrowIfCancellationRequested();
                    current = null;
                    history.Clear();
                    connectionError = ex switch
                    {
                        NotSupportedException => "version",
                        UnauthorizedAccessException => "permission",
                        InvalidDataException or JsonException => "response",
                        _ => connectionError == "launch" ? "launch" : "offline"
                    };
                }
                try
                {
                    await RefreshExtras();
                    connecting = false;
                    starting = false;
                    Refresh();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    uiError = ex.Message;
                }
                if (launchMonitor && current == null && connectionError == "offline") StartOrShow();
                launchMonitor = false;
                await Task.Delay(TimeSpan.FromSeconds(current?.StatusRefreshSeconds ?? 2), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Window closure cancels polling independently of the daemon.
        }
        catch (Exception ex)
        {
            uiError = ex.Message;
        }
    }

    private void PrimaryClick(object sender, RoutedEventArgs args) => StartOrShow();

    private void StartOrShow()
    {
        if (current != null)
        {
            Navigate("processes");
            return;
        }
        if (starting || connecting)
        {
            return;
        }
        try
        {
            var executable = DaemonExecutable();
            using var child = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executable)!,
                CreateNoWindow = true
            }) ?? throw new InvalidOperationException();
            starting = true;
            connectionError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            connectionError = "launch";
        }
        Refresh();
    }

    private static string DaemonExecutable()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "AgentGuard.Daemon.exe");
        if (File.Exists(path))
        {
            return path;
        }

        // Development builds live in matching sibling project trees, including the publish suffix.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && directory.Name != "AgentGuard.UI")
        {
            directory = directory.Parent;
        }
        if (directory?.Parent?.Name == "src")
        {
            var relative = Path.GetRelativePath(directory.FullName, AppContext.BaseDirectory);
            path = Path.Combine(directory.Parent.FullName, "AgentGuard.Daemon", relative, "AgentGuard.Daemon.exe");
            if (File.Exists(path))
            {
                return path;
            }
        }
        throw new FileNotFoundException("Missing AgentGuard daemon.");
    }

    private void ConfigureShell()
    {
        Query.PlaceholderText = "Search agents, processes and disks";
        BuildNavigation();
        Refresh();
    }

    private string OfflineMessage() => connectionError switch
    {
        "version" => "Use matching dashboard and daemon versions.",
        "permission" => "Run both apps in the same Windows account.",
        "response" => "Invalid reply. Retrying automatically.",
        "launch" => "Could not start the daemon. Check the published files.",
        _ => "Start monitoring to see live agent activity."
    };

    private void Refresh()
    {
        var status = current;
        var data = status?.Monitoring;
        var connected = status != null;
        var waiting = connecting || starting;
        var state = connected ? "Connected" :
            waiting ? "Connecting" : "Disconnected";
        if (ConnectionStatus.Text != state)
        {
            ConnectionStatus.Text = state;
            AutomationProperties.SetItemStatus(ConnectionStatus, connected ? "Connected" : waiting ? "Connecting" : "Disconnected");
            StateDot.Fill = connected ? Accent() : Gray(124);
            FrameworkElementAutomationPeer.FromElement(ConnectionStatus)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        Description.Text = data switch
        {
            { Error: not null } => "Process inventory unavailable. Retrying.",
            not null => string.Join("  ·  ", data.Agents.Select(a => a.Name)) +
                $"   |   {data.TotalProcesses} active processes",
            _ when waiting || connected => "Waiting for data…",
            _ => OfflineMessage()
        };
        DaemonDetails.Text = status == null ? "" :
            $"Started {status.StartedUtc.ToLocalTime():HH:mm}   ·   PID {status.ProcessId}   ·   v{status.ApplicationVersion}";
        var config = status?.ConfigurationState switch
        {
            "Recovered" => "Settings recovered from backup.",
            "Unavailable" => "Settings unavailable. Using defaults.",
            _ => ""
        };
        if (status?.Storage?.Drives.FirstOrDefault(d => d.CriticalWarning > 0 || d.Health == "Unhealthy") is { } warning)
            config += "   Critical drive warning " + warning.Model;
        if (data?.Alerts.FirstOrDefault() is { } alert && data.Sampled - alert.Detected < TimeSpan.FromMinutes(1))
            config += "   High write rate " + alert.Agent + "   " + Rate(alert.MbPerMinute);
        UpdateProtection();
        if (uiError != null) config += "   " + uiError;
        ConfigurationStatus.Text = config;
        ConfigurationStatus.Visibility = ShowWhen(config.Length != 0);

        Headline.Text = !connected ? state : preferences.MonitoringEnabled ? "Live monitoring" : "Monitoring paused";
        Primary.Content = connected ? "Processes" : "Start monitor";
        Primary.IsEnabled = !waiting && connectionError is not ("version" or "permission" or "response");
        var measured = data is { Error: null };
        Summary.Text = measured && data!.MbPerMinute.HasValue ? Rate(data.MbPerMinute) : "—";
        Peak.Text = history.Count < 2 ? "" :
            "Peak" + "   " + Rate(history.Max(sample => sample.Rate));
        HistoryCaption.Text = history.Count > 1
            ? $"{history.Peek().Time.LocalDateTime:HH:mm:ss}   —   {history.Last().Time.LocalDateTime:HH:mm:ss}"
            : "Waiting for samples";
        if (page == "home")
        {
            DrawHistory();
            RenderCards(data, status?.Storage);
            Overview(data,status?.Storage);
        }
        else
        {
            RenderPage();
        }
    }

    private static Visibility ShowWhen(bool show) => show ? Visibility.Visible : Visibility.Collapsed;
    private static string Mb(ulong value) => $"{value / 1e6:N2} MB";
    private static string Rate(double? rate) => rate.HasValue ? $"{rate:N2} MB/min" : "—";
    private SolidColorBrush Gray(int intensity)
    {
        byte value = (byte)(Shell.ActualTheme == ElementTheme.Light ? 255 - intensity : intensity);
        return new(ColorHelper.FromArgb(255, value, value, value));
    }

    private void ResizeLayout(object sender, SizeChangedEventArgs args)
    {
        if (!ready)
        {
            return;
        }
        var width = args.NewSize.Width;
        var oldCompact = compact;
        var oldNarrow = narrow;
        compact = width < 1040;
        narrow = width < 790;
        SidebarWidth.Width = new GridLength(compact ? 76 : 194);
        KeyHint.Visibility = ShowWhen(width > 590);
        StateGroup.Visibility = ShowWhen(width > 490);
        Brand.Visibility = ShowWhen(!compact);
        ContentPanel.Margin = new Thickness(compact ? 16 : 25,34,compact ? 16 : 34,34);
        Headline.FontSize = width < 800 ? 31 : width < 1250 ? 39 : 50;
        Grid.SetColumn(Hero,narrow ? 0 : 1);
        Grid.SetColumnSpan(Hero,narrow ? 2 : 1);
        Grid.SetRow(FlowArt,narrow ? 1 : 0);
        Grid.SetColumnSpan(FlowArt,narrow ? 2 : 1);
        FlowArt.Height = narrow ? 350 : 396;
        Actions.Orientation = width < 550 ? Orientation.Vertical : Orientation.Horizontal;
        if (oldCompact != compact || oldNarrow != narrow)
        {
            BuildNavigation();
            Refresh();
        }
    }
}
