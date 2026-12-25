using System.Text.Json;
using AgentGuard.Contracts.Protocol;
using AgentGuard.Infrastructure.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using FilePath = System.IO.Path;

namespace AgentGuard.UI;

public sealed partial class MainWindow
{
    private readonly Queue<(DateTimeOffset Time, double Rate)> history = new();
    private readonly Dictionary<string, Button> links = [];
    private readonly Dictionary<string, TextBlock> cardValues = [];
    private string cardsKey = "";
    private static readonly string[] Sections = ["home","optimizer","disks","agents","projects","analytics","center","activity","integrations","settings","about"];

    private (string Title, string Icon) Section(string key) => key switch
    {
        "optimizer" => ("Token Guardian","\uE945"),
        "projects" => ("Projects", "\uE8B7"),
        "integrations" => ("Integrations","\uE774"),
        "activity" => ("Activity", "\uE81C"),
        "settings" => ("Settings", "\uE713"),
        "agents" => ("AI Agents", "\uE7C1"),
        "automation" => ("Automation", "\uE895"),
        "processes" => ("Processes", "\uE9D9"),
        "disks" => ("Storage Health", "\uEDA2"),
        "alerts" => ("Alerts", "\uEA8F"),
        "analytics" => ("Analytics", "\uE9D2"),
        "center" => ("Optimization","\uE9D9"),
        "about" => ("About", "\uE946"),
        "search" => ("Search", "\uE721"),
        "welcome" => ("Set up AgentGuard", "\uE8FB"),
        _ => ("Dashboard", "\uE80F")
    };

    private SolidColorBrush Accent() => Gray(240);

    private TextBlock Label(string value, double size = 15, bool bold = false, int shade = 245) => new()
    {
        Text = value,
        FontFamily = (FontFamily)Shell.Resources[bold ? "StrongFace" : "NormalFace"],
        FontSize = size,
        FontWeight = bold ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
        Foreground = Gray(shade),
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };

    private FontIcon Icon(string glyph, double size) => new()
    {
        Glyph = glyph, FontSize = size, Foreground = Gray(220), VerticalAlignment = VerticalAlignment.Center
    };

    private void BuildNavigation()
    {
        Navigation.Children.Clear();
        Foot.Children.Clear();
        links.Clear();
        foreach (var key in Sections)
        {
            if (key == "analytics") Navigation.Children.Add(new Border { Height=1, Background=Gray(72), Margin=new Thickness(4,14,4,14) });
            var (title, glyph) = Section(key);
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 13, FlowDirection = ContentPanel.FlowDirection
            };
            var icon = Icon(glyph, 18);
            icon.Foreground = Accent();
            
            if (!compact)
            {
                row.Children.Add(Label(title, 14, true, 222));
            }
            row.Children.Add(icon);
            var button = new Button
            {
                Style = (Style)Shell.Resources["Flat"], Tag = key, Content = row,
                Height = 49, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = compact ? HorizontalAlignment.Center :
                    HorizontalAlignment.Right,
                Padding = new Thickness(compact ? 4 : 16, 0, compact ? 4 : 16, 0)
            };
            AutomationProperties.SetAutomationId(button, "Nav_" + key);
            AutomationProperties.SetName(button, title);
            ToolTipService.SetToolTip(button, title);
            button.Click += NavigateClick;
            links.Add(key, button);
            (key == "about" ? Foot : Navigation).Children.Add(button);
        }
        MarkSelection();
    }

    private void MarkSelection()
    {
        foreach (var (key, button) in links)
        {
            button.Background = key == page ? Gray(58) : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
    }

    private void NavigateClick(object sender, RoutedEventArgs args) => Navigate((string)((Button)sender).Tag);
    private void GoDisks(object sender, RoutedEventArgs args) => Navigate("disks");
    private void OpenSearch(object sender, RoutedEventArgs args) => Navigate("search");
    private void SearchShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        Navigate("search");
    }

    private void BackShortcut(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (page != "home")
        {
            args.Handled = true;
            Navigate("home");
        }
    }

    private void FilterChanged(object sender, TextChangedEventArgs args)
    {
        if (ready && page == "search")
        {
            RenderPage();
        }
    }

    private void Navigate(string target, string? agent = null)
    {
        scanning?.Cancel();
        RememberDraft();
        page = target;
        BuildTools();
        agentFilter = agent;
        Home.Visibility = ShowWhen(target == "home");
        PagePanel.Visibility = ShowWhen(target != "home");
        Query.Visibility = ShowWhen(target == "search");
        Query.Text = "";
        if (target != "home" && target != "search") PageTitle.Focus(FocusState.Programmatic);
        MarkSelection();
        Scroll.ChangeView(null, 0, null, true);
        Refresh();
        if (target == "search")
        {
            Query.Focus(FocusState.Programmatic);
        }
    }

    private void RenderPage()
    {
        PageTitle.Text = Section(page).Title + (agentFilter == null ? "" : "   ·   " + agentFilter);
        var rows = new List<(string Title, string Info)>();
        var data = current?.Monitoring;
        var storage = current?.Storage;
        if (page is "activity" or "settings" or "projects" or "integrations" or "optimizer" or "analytics" or "center" or "welcome")
        {
            if (page == "center") RenderCenter();
            else if (page == "analytics") RenderAnalytics();
            else if (page == "welcome") RefreshSetup();
            else if (page == "activity") RenderActivity();
            else UpdateRows([]);
            return;
        }
        if (page == "about")
        {
            var version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "2.0.1";
            rows.Add(("AgentGuard " + version, "Automatic log filtering and storage monitoring for Windows"));
            rows.Add((ConnectionStatus.Text, current == null ? OfflineMessage() : DaemonDetails.Text));
        }
        else if (current == null)
        {
            rows.Add((ConnectionStatus.Text, OfflineMessage()));
        }
        else
        {
            if (page is "automation" or "search" && current.Automation is { } auto)
            {
                var state = auto.State;
                rows.Add((state, $"{auto.Approved} approved jobs" + "   " + auto.Issue));
                if (auto.Recovered) rows.Add(("Recovered after interruption",
                    "Previous jobs were not replayed."));
                if (auto.Issue == "PendingReview") rows.Add(("Review required", "operations / auto-pending.json"));
                rows.Add(("Watched folders", auto.Roots.Length == 0 ?
                    "Open Folders and permissions in Settings." : string.Join("\n", auto.Roots)));
                rows.Add(($"Projects ({auto.Projects.Length})",
                    (auto.Partial ? "Partial scan" + "\n" : "") + string.Join("\n", auto.Projects)));
                foreach (var result in auto.Results)
                    rows.Add(("Last cycle", result == "NoApprovedJobs" ?
                        "No jobs approved." : result));
            }
            if (page == "disks") RefreshHealth(storage);
            if (page is "disks" or "search")
            {
                if (storage == null)
                {
                    rows.Add(("Reading drives…", ""));
                }
                else
                {
                    if (page == "search") foreach (var drive in storage.Drives)
                    {
                        rows.Add((drive.Model, DiskSummary(drive) + "\n" +
                            "Temperature" + " " + Unit(drive.Temperature, "°C") + "    ·    " +
                            "Wear" + " " + Unit(drive.Wear, "%") + "    ·    " +
                            "Power on" + " " + Unit(drive.Hours, " h") + "\n" +
                            "Read errors" + " " + Unit(drive.ReadErrors, "") + "    ·    " +
                            "Write errors" + " " + Unit(drive.WriteErrors, "") +
                            (drive.Ata is { } ata ? "\n" +
                                "Reallocated sectors" + " " + Unit(ata.Reallocated, "") +
                                "    ·    " + "Pending" + " " + Unit(ata.Pending, "") +
                                "    ·    " + "Uncorrectable" + " " + Unit(ata.Uncorrectable, "") +
                                "\nCRC   " + Unit(ata.CrcErrors, "") + "    ·    " +
                                (ata.PredictedFailure ? "Failure predicted" : "No failure predicted") : "") +
                            (drive.CriticalWarning is int warning ? "\n" +
                                "Host writes" + " " + (drive.HostWriteBytes is long bytes ? $"{bytes / 1e12:N3} TB" : "—") +
                                "    ·    " + "Media errors" + " " + Unit(drive.MediaErrors, "") +
                                "    ·    " + "Critical warning" + $" 0x{warning:X2}" : "") + "\n" + drive.Source));
                    }
                    if (data != null)
                    {
                        foreach (var a in data.Agents)
                            rows.Add((a.Name + " · WAL", a.WalBytes.HasValue ? $"{a.WalFiles} WAL  ·  {a.WalBytes / 1e6:N2} MB  ·  {a.ShmFiles} SHM" : "—"));
                        rows.Add(("Process Write I/O", string.Join("   ·   ", history.TakeLast(6).Select(h => $"{h.Time.LocalDateTime:HH:mm}   {Rate(h.Rate)}"))));
                    }
                    foreach (var disk in (storage.Activity ?? []).GroupBy(item => item.Volume))
                    {
                        var samples = disk.TakeLast(7).ToArray();
                        var points = samples.Zip(samples.Skip(1)).Where(pair => pair.Second.WrittenBytes >= pair.First.WrittenBytes &&
                            pair.Second.ReadBytes >= pair.First.ReadBytes).Select(pair =>
                            $"{pair.First.Sampled.LocalDateTime:HH:mm} – {pair.Second.Sampled.LocalDateTime:HH:mm}    " +
                            $"{(pair.Second.ReadBytes-pair.First.ReadBytes)/1e6:N1} / {(pair.Second.WrittenBytes-pair.First.WrittenBytes)/1e6:N1} MB").ToArray();
                        rows.Add((disk.Key + " · Read / write",
                            points.Length == 0 ? "Waiting for next five-minute sample" : string.Join("\n",points)));
                    }
                    if (storage.Notice != null)
                    {
                        rows.Add(("Storage limits", StorageNotice(storage)));
                    }
                }
            }
            if (page != "disks" && (data == null || data.Error != null))
            {
                rows.Add(("Process data unavailable", data?.Error ?? ""));
            }
            else if (data != null)
            {
                if (page is "agents" or "search")
                {
                    foreach (var agent in data.Agents)
                    {
                        var parts = new List<string?> { AgentState(agent), Inspector(agent,data), agent.Version, agent.Executable,
                            agent.Cli == null ? null : "PATH   " + agent.Cli, agent.Home, string.Join("   ·   ", agent.Locations) };
                        if (agent.WalFiles.HasValue)
                        {
                            parts.Add($"WAL   {agent.WalFiles}   ·   {agent.WalBytes / 1e6:N2} MB   ·   SHM   {agent.ShmFiles}");
                        }
                        rows.Add((agent.Name, string.Join("\n", parts.Where(value => !string.IsNullOrEmpty(value)))));
                    }
                }
                if (page is "processes" or "search")
                {
                    if (data.Unavailable > 0 || data.TotalProcesses > data.Processes.Length)
                    {
                        rows.Add(("Monitoring coverage",
                            $"{data.Processes.Length} of {data.TotalProcesses} processes, {data.Unavailable} inaccessible"));
                    }
                    foreach (var process in data.Processes.Where(p => agentFilter == null || p.Agent == agentFilter))
                    {
                        rows.Add(($"{process.Name}   ·   PID {process.Pid}",
                            $"{process.Agent}    ·    {Rate(process.MbPerMinute)}    ·    {Mb(process.SessionBytes)}\nCPU {Percent(process.CpuPercent)}   ·   RAM {Size(process.WorkingSet)}   ·   Read {Mb(process.Reads)}   ·   Written {Mb(process.Writes)}\n{process.Path}"));
                    }
                }
                if (page is "alerts" or "search")
                {
                    if (data.Alerts.Length == 0 && current.Automation?.LastAlert is { } last)
                        rows.Add(("Last recorded alert", $"{last.Agent}   ·   {Rate(last.MbPerMinute)}   ·   {last.Detected.LocalDateTime:g}"));
                    foreach (var alert in data.Alerts)
                    {
                        rows.Add(($"{alert.Agent}   ·   {alert.Name}   ·   PID {alert.Pid}",
                            $"{alert.Detected.ToLocalTime():g}   ·   {Rate(alert.MbPerMinute)}   ·   {alert.Duration:N1} s\n{alert.Path}"));
                    }
                }
            }
        }
        if (page == "search" && !string.IsNullOrWhiteSpace(Query.Text))
        {
            var query = Query.Text.Trim();
            rows.RemoveAll(row => !(row.Title + " " + row.Info).Contains(query, StringComparison.OrdinalIgnoreCase));
        }
        if (rows.Count == 0)
        {
            rows.Add((page == "alerts" ? "No alerts this session." :
                "No results.", ""));
        }
        UpdateRows(rows);
    }

    private void UpdateRows(List<(string Title, string Info)> rows)
    {
        while (Details.Children.Count > rows.Count)
        {
            Details.Children.RemoveAt(Details.Children.Count - 1);
        }
        for (var index = 0; index < rows.Count; index++)
        {
            if (Details.Children.Count == index)
            {
                var panel = new StackPanel { Spacing = 6 };
                panel.Children.Add(Label("", 20, true));
                var info = Label("", 15, false, 206);
                info.IsTextSelectionEnabled = true;
                panel.Children.Add(info);
                Details.Children.Add(new Border
                {
                    Background = Gray(39), CornerRadius = new CornerRadius(22), Padding = new Thickness(23, 18, 23, 18), Child = panel
                });
            }
            var stack = (StackPanel)((Border)Details.Children[index]).Child;
            var title = (TextBlock)stack.Children[0];
            var content = (TextBlock)stack.Children[1];
            if (title.Text != rows[index].Title)
            {
                title.Text = rows[index].Title;
            }
            if (content.Text != rows[index].Info)
            {
                content.Text = rows[index].Info;
                content.Visibility = ShowWhen(content.Text.Length > 0);
            }
        }
    }

    private string Unit(long? number, string unit) => number.HasValue ? $"\u2066{number}{unit}\u2069" : "Unavailable";

    private string AgentState(AgentInfo agent) => agent.RunningCount > 0 ?
        $"{agent.RunningCount} active processes" :
        agent.Executable != null ? "Detected" :
        agent.Home != null ? "Profile found" : "Not detected";

    private string DiskSummary(DiskInfo disk)
    {
        var health = disk.Health switch
        {
            "Healthy" => "Healthy",
            "Warning" => "Warning",
            "Unhealthy" => "Unhealthy",
            _ => disk.Health
        };
        var capacity = disk.Capacity.HasValue ? $"{disk.Capacity / 1e9:N1} GB" : "—";
        return $"{disk.Media}    ·    {capacity}    ·    {health}";
    }

    private static string StorageNotice(StorageReport report) => report.Notice ?? "";

    private void RenderCards(MonitoringSnapshot? data, StorageReport? storage)
    {
        var key = $"{narrow}-{current != null}-{data?.Error}-" +
            string.Join("|", data?.Agents.Select(a => a.Name) ?? []) + "/" +
            string.Join("|", storage?.Drives.Select(d => d.Model) ?? []);
        if (cardsKey != key)
        {
            cardsKey = key;
            cardValues.Clear();
            ResetGrid(AgentCards, narrow ? 1 : 3);
            ResetGrid(DiskCards, narrow ? 1 : 2);
            if (data is { Error: null })
            {
                foreach (var agent in data.Agents)
                {
                    AddCard(AgentCards, agent.Name, agent.Name, agent.Name == "Codex" ? "\uE943" : "\uE7C1",
                        () => Navigate("processes", agent.Name));
                }
            }
            AddCard(AgentCards, "alerts", "Alerts", "\uEA8F", () => Navigate("alerts"));
            if (storage?.Drives.Length > 0)
            {
                for (var i = 0; i < storage.Drives.Length; i++)
                {
                    AddCard(DiskCards, $"drive{i}", storage.Drives[i].Model, "\uEDA2", () => Navigate("disks"));
                }
            }
            else
            {
                AddCard(DiskCards, "drive0", "Disk inventory", "\uEDA2", () => Navigate("disks"));
            }
        }
        if (data is { Error: null })
        {
            foreach (var agent in data.Agents)
            {
                cardValues[agent.Name].Text = AgentState(agent);
            }
        }
        cardValues["alerts"].Text = data is { Error: null } ?
            $"{data.AlertCount} this session" : "—";
        if (storage?.Drives.Length > 0)
        {
            for (var i = 0; i < storage.Drives.Length; i++)
            {
                var drive = storage.Drives[i];
                cardValues[$"drive{i}"].Text = DiskSummary(drive);
                if (cardValues.TryGetValue($"drive{i}Temp", out var temperature))
                    temperature.Text = drive.Temperature is int celsius ? $"{celsius} °C" : "—";
            }
        }
        else
        {
            cardValues["drive0"].Text = current == null ? "—" : storage == null ? "Reading Windows…" : "Unavailable";
        }
        DiskNotice.Text = storage == null ? "" : StorageNotice(storage);
    }

    private static void ResetGrid(Grid grid, int count)
    {
        grid.Children.Clear();
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Clear();
        for (var i = 0; i < count; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }
    }

    private void AddCard(Grid grid, string key, string title, string glyph, Action action)
    {
        var disk = grid == DiskCards;
        var panel = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(Label(title, disk ? 20 : 19, true));
        var value = Label("", 14, false, 210);
        cardValues[key] = value;
        if (key == "drive0")
        {
            AutomationProperties.SetAutomationId(value, "Disks");
        }
        panel.Children.Add(value);
        var inner = new Grid { ColumnSpacing = 15 };
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (disk && current?.Storage?.Drives.FirstOrDefault(d => d.Model == title) is { } drive)
        {
            inner.Children.Add(new Image { Width = 70, Height = 70, Source = new Microsoft.UI.Xaml.Media.Imaging.SvgImageSource(
                new Uri(drive.Media == "HDD" ? "ms-appx:///Art/HDD.svg" : "ms-appx:///Art/SSD.svg")) });
        }
        else
        {
            var symbol = Icon(glyph, 21);
            symbol.Foreground = key == "alerts" ? new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255,192,192,192)) : Accent();
            inner.Children.Add(new Border { Background = Gray(30), Width = 43, Height = 43, CornerRadius = new CornerRadius(15), Child = symbol });
        }
        inner.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        inner.ColumnDefinitions[1].Width = GridLength.Auto;
        Grid.SetColumn((FrameworkElement)inner.Children[0],1);
        panel.HorizontalAlignment = HorizontalAlignment.Right;
        foreach (TextBlock line in panel.Children) line.TextAlignment = TextAlignment.Right;
        inner.Children.Add(panel);
        if (disk)
        {
            inner.RowDefinitions.Add(new RowDefinition());
            inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var strip = new Grid { Background = Gray(26), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 8, 0, 0) };
            var temp = Label("", 15, true);
            temp.Foreground = Accent();
            temp.FlowDirection = FlowDirection.LeftToRight;
            cardValues[key + "Temp"] = temp;
            var caption = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };
            caption.Children.Add(Label("View details", 14, true));
            caption.Children.Add(temp);
            caption.HorizontalAlignment = HorizontalAlignment.Right;
            strip.Children.Add(caption);
            var arrow = Icon("\uE72A", 15);
            arrow.HorizontalAlignment = HorizontalAlignment.Left;
            strip.Children.Add(arrow);
            Grid.SetRow(strip, 1);
            Grid.SetColumnSpan(strip, 2);
            inner.Children.Add(strip);
        }
        var card = new Button
        {
            Content = inner, Background = Gray(disk ? 48 : 38), CornerRadius = new CornerRadius(disk ? 28 : 23),
            BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
            MinHeight = disk ? 138 : 90, Padding = new Thickness(disk ? 24 : 18, 16, disk ? 24 : 18, 16)
        };
        AutomationProperties.SetName(card, title);
        card.Click += (_, _) => action();
        var index = grid.Children.Count;
        var columns = grid.ColumnDefinitions.Count;
        if (index % columns == 0)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        Grid.SetRow(card, index / columns);
        Grid.SetColumn(card, columns - 1 - index % columns);
        grid.Children.Add(card);
    }

    private void AddSample(MonitoringSnapshot? data)
    {
        if (data?.MbPerMinute is not double rate || data.Error != null)
        {
            history.Clear();
            return;
        }
        if (history.Count > 0 && history.Last().Time >= data.Sampled)
        {
            return;
        }
        history.Enqueue((data.Sampled, rate));
        while (history.Count > 60 || data.Sampled - history.Peek().Time > TimeSpan.FromMinutes(5))
        {
            history.Dequeue();
        }
    }

    private bool showTokens;
    private void SwitchHistory(object sender, RoutedEventArgs e)
    {
        showTokens=!showTokens;
        SwitchPlot.Content=showTokens ? "Disk I/O" : "Tokens";
        PlotTitle.Text=showTokens ? "Est. tokens saved" : "Process Write I/O";
        Refresh();
    }

    private void GraphSizeChanged(object sender, SizeChangedEventArgs args) => DrawHistory();

    private void DrawHistory()
    {
        if (!ready)
        {
            return;
        }
        var samples=history;
        if (showTokens)
        {
            samples=new();
            var today=DateOnly.FromDateTime(DateTime.Today);
            foreach(var day in totals?.Days??[])
                if (day.Day>today.AddDays(-7) && day.Day<=today)
                    samples.Enqueue((new DateTimeOffset(day.Day.ToDateTime(TimeOnly.MinValue)),(day.Input-day.Output)/4));
            Summary.Text=samples.Count==0 ? "—" : $"≈ {samples.Last().Rate:N0}";
            Peak.Text="Most recent recorded day · Local estimates";
            HistoryCaption.Text=samples.Count==0 ? "No recorded reductions this week" :
                $"{samples.Peek().Time:MMM dd}   —   {samples.Last().Time:MMM dd}    ·    {samples.Count} recorded days";
        }
        Plot.Children.Clear();
        WaitingIcon.Visibility = ShowWhen(samples.Count < 2);
        var width = Plot.ActualWidth - 12;
        var height = Plot.ActualHeight - 14;
        if (width <= 0 || height <= 0 || samples.Count < 2)
        {
            return;
        }
        for (var i = 0; i <= 4; i++)
        {
            var y = 7 + height * i / 4;
            Plot.Children.Add(new Line { X1 = 6, Y1 = y, X2 = width + 6, Y2 = y, Stroke = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255, 64, 64, 64)), StrokeThickness = 1 });
        }
        var peak = Math.Max(0.01, samples.Max(item => item.Rate));
        var duration = (samples.Last().Time - samples.Peek().Time).TotalSeconds;
        var curve = new Polyline { Stroke = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255,245,245,245)), StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fill.GradientStops.Add(new GradientStop { Color = Microsoft.UI.ColorHelper.FromArgb(105, 230, 230, 230) });
        fill.GradientStops.Add(new GradientStop { Color = Microsoft.UI.ColorHelper.FromArgb(0, 230, 230, 230), Offset = 1 });
        var area = new Polygon { Fill = fill };
        area.Points.Add(new Point(6, height + 7));
        foreach (var sample in samples)
        {
            var x = 6 + width * (sample.Time - samples.Peek().Time).TotalSeconds / duration;
            var point = new Point(x, 7 + height * (1 - sample.Rate / peak));
            curve.Points.Add(point);
            area.Points.Add(point);
        }
        area.Points.Add(new Point(width + 6, height + 7));
        Plot.Children.Add(area);
        Plot.Children.Add(curve);
        var dot = new Ellipse { Width = 10, Height = 10, Fill = curve.Stroke };
        Canvas.SetLeft(dot, width + 1);
        Canvas.SetTop(dot, curve.Points.Last().Y - 5);
        Plot.Children.Add(dot);
    }
}
