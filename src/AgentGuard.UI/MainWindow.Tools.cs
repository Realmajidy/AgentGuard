using AgentGuard.Core.Models;
using AgentGuard.Contracts.Protocol;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Text.Json;

namespace AgentGuard.UI;

public sealed partial class MainWindow
{
    private string volume = "";
    private ActivityItem[] activityItems = [];
    private Func<ActivityItem,bool>? filter;
    private int limit = 60;

    private void BuildTools()
    {
        diskList = null;
        ToolsPanel.Children.Clear();
        groupStart = 0;
        Outcome.Text = "";
        filter = null;
        try
        {
            switch (page)
            {
                case "settings": SettingsForm(); break;
                case "activity": ActivityForm(); break;
                case "projects": ScanForm(); break;
                case "integrations": ProjectsForm(); break;
                case "welcome": SetupForm(); break;
                case "optimizer": Playground(); break;
                case "analytics": AnalyticsForm(); break;
                case "center": CenterForm(); break;
                case "agents": InspectorForm(); break;
                case "about": ActionButton("Run setup again", () => Go("welcome")); break;
                case "disks": StorageForm(); break;
            }
        }
        catch (Exception ex) { Outcome.Text = ex.Message; }
    }

    private TControl Put<TControl>(TControl control) where TControl : FrameworkElement
    {
        ToolsPanel.Children.Add(control);
        return control;
    }

    private TextBox Field(string title, string? value = "", bool lines = false)
    {
        var box = Put(new TextBox { Header = title, Text = value ?? "", AcceptsReturn = lines,
            MinHeight = lines ? 86 : 38, TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.LeftToRight });
        AutomationProperties.SetName(box, title);
        return box;
    }

    private ComboBox Choice(string title, string[] items, string? selected = null)
    {
        var box = Put(new ComboBox { Header = title, ItemsSource = items, HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = Math.Max(0, Array.IndexOf(items, selected)) });
        AutomationProperties.SetName(box, title);
        return box;
    }

    private Button ActionButton(string title, Func<Task> command)
    {
        var button = Put(new Button { Content = title, Style = (Style)Shell.Resources["Pill"] });
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await command(); }
            catch (Exception ex) { Outcome.Text = ex.Message; }
            finally { button.IsEnabled = true; }
        };
        return button;
    }

    private int groupStart;
    private void Fold(string title, string glyph, bool open = false)
    {
        var items = new StackPanel { Spacing = 12 };
        while (ToolsPanel.Children.Count > groupStart)
        {
            var next = ToolsPanel.Children[groupStart];
            ToolsPanel.Children.RemoveAt(groupStart);
            items.Children.Add(next);
        }
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        var icon = Icon(glyph, 20);
        icon.Foreground = Accent();
        header.Children.Add(icon);
        header.Children.Add(Label(title, 17, true));
        Put(new Expander { Header = header, Content = items, IsExpanded = open,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(18) });
        groupStart = ToolsPanel.Children.Count;
    }

    private void SettingsForm()
    {
        var s = preferences;
        CheckBox Check(string label, bool value) => Put(new CheckBox { Content = label, IsChecked = value });
        TextBox Number(string label, int value) => Field(label, value.ToString());
        TextBox Paths(string label, string[]? values) => Field(label, string.Join("\r\n", values ?? []), true);
        static string[]? Lines(TextBox field) => string.IsNullOrWhiteSpace(field.Text) ? null :
            field.Text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        
        string[] themes = ["Dark","Light","System"];
        string[] labels = themes;
        var theme = Choice("Theme", labels, labels[Array.IndexOf(themes,s.Theme)]);
        var inTray = Check("Run in tray",s.Tray);
        var minimized = Check("Start minimized to tray",s.StartMinimized);
        var notifications = Check("Tray notifications",s.Notifications);
        Check("Start with Windows · system changes restricted",false).IsEnabled = false;
        Fold("Appearance and startup", "\uE790", true);
        var enabled = Check("Enable monitoring",s.MonitoringEnabled);
        var sample = Number("Sample interval (1–60 s)",s.SampleSeconds);
        var threshold = Number("Write threshold (MB/min)",s.AlertMbPerMinute);
        var duration = Number("Sustained duration (s)",s.SustainedSeconds);
        var cool = Number("Cooldown (s)",s.CooldownSeconds);
        Fold("Monitoring and alerts", "\uEA8F");
        var debounce = Number("Exit delay (s)",s.ExitDebounceSeconds);
        var paused = Check("Pause automatic optimization",s.PauseOptimization);
        var days = Number("Approved log retention (days)",s.LogDays);
        var max = Number("Log size limit (MB)",s.MaxLogMb);
        Fold("Optimization and retention", "\uE90F");
        var backup = Check("Back up previous settings",s.BackupSettings);
        var record = Check("Record context reduction",s.RecordEfficiency);
        var price = Field("Input price in USD per million tokens (optional)", s.PricePerMillion?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        ActionButton("Edit filtering profile in Token Guardian", () => Go("optimizer"));
        Fold("Backup and Token Guardian", "\uE8B7");
        Put(Label("Absolute local drive paths, one per line",18,true));
        var roots = Paths("Watched roots",s.ProjectRoots);
        var repair = Paths("Automatically restore missing AgentGuard hooks in these projects when idle",s.HookProjects);
        var db = Paths("Authorize recurring database checkpoints",s.AutoCheckpointDatabases);
        var logs = Paths("Authorize recurring log quarantine",s.AutoQuarantineLogs);
        Fold("Folders and permissions", "\uE8B7");
        static bool SamePaths(string[]? first, string[]? second) =>
            (first ?? []).SequenceEqual(second ?? [], StringComparer.OrdinalIgnoreCase);
        var save = ActionButton("Save settings", async () =>
        {
            var next = s with
            {
                Theme=themes[theme.SelectedIndex], Tray=inTray.IsChecked==true, StartMinimized=minimized.IsChecked==true,
                Notifications=notifications.IsChecked==true, MonitoringEnabled=enabled.IsChecked==true,
                SampleSeconds=int.Parse(sample.Text), AlertMbPerMinute=int.Parse(threshold.Text),
                SustainedSeconds=int.Parse(duration.Text), CooldownSeconds=int.Parse(cool.Text), ExitDebounceSeconds=int.Parse(debounce.Text),
                PauseOptimization=paused.IsChecked==true, LogDays=int.Parse(days.Text), MaxLogMb=int.Parse(max.Text),
                BackupSettings=backup.IsChecked==true, RecordEfficiency=record.IsChecked==true, PricePerMillion=string.IsNullOrWhiteSpace(price.Text) ? null : decimal.Parse(price.Text,System.Globalization.CultureInfo.InvariantCulture),
                ProjectRoots=Lines(roots), HookProjects=Lines(repair), AutoCheckpointDatabases=Lines(db), AutoQuarantineLogs=Lines(logs)
            };
            if (next.StartMinimized && !next.Tray) throw new InvalidDataException("Enable tray first");
            if (!SamePaths(next.HookProjects, s.HookProjects) && next.HookProjects is { Length: > 0 } &&
                !await Confirm("Automatically create or update AgentGuard hooks in these folders?\n"+repair.Text)) return;
            if ((!SamePaths(next.AutoCheckpointDatabases, s.AutoCheckpointDatabases) || !SamePaths(next.AutoQuarantineLogs, s.AutoQuarantineLogs)) &&
                (next.AutoCheckpointDatabases is { Length: > 0 } || next.AutoQuarantineLogs is { Length: > 0 }) &&
                !await Confirm("Allow recurring operations on these files?" + "\n" + db.Text + "\n" + logs.Text)) return;
            await Save(next);
        });
        save.Background = Accent();
        save.Foreground = Gray(16);
        AutomationProperties.SetAutomationId(save, "SaveSettings");
        ActionButton("Reset to defaults",async () =>
        {
            if (await Confirm("Reset settings?") && await Save(GuardianSettings.Defaults)) BuildTools();
        });
    }

    private void ProjectsForm()
    {
        var projects = current?.Automation?.Projects ?? [];
        Put(Label("Watched roots",19,true));
        Put(Label(string.Join("\n",preferences.ProjectRoots ?? [])));
        ActionButton("Edit roots", () => { Navigate("settings"); return Task.CompletedTask; });
        Fold("Projects", "\uE8B7",true);
        var agent = Choice("Agent",["codex","antigravity"]);
        var paths = Choice("Discovered projects",["Custom path",..projects]);
        var root = Field("Project or global root (absolute local path)",selectedProject);
        AutomationProperties.SetAutomationId(root,"RuleRoot");
        paths.SelectionChanged += (_,_) => root.Text = paths.SelectedIndex > 0 ? (string)paths.SelectedItem : "";
        foreach (var item in current?.Monitoring?.Agents ?? [])
        {
            var home = item.Home;
            Put(Label($"{item.Name}   ·   {item.Version ?? "—"}\n{home}"));
            if (LocalPathPolicy.IsValid(home))
                ActionButton(item.Name + " · " + "Global", () =>
                {
                    agent.SelectedIndex = item.Name.Contains("codex",StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                    root.Text = home!;
                    return Task.CompletedTask;
                });
            else Put(Label("Global changes outside local drives are disabled"));
        }
        Fold("Choose agent and project", "\uE7C1", true);
        var mode = Choice("Plugin action",["Validate","Install","Update","Repair","Uninstall","Backup","Restore"]);
        var receipt = Field("Receipt ID for restore");
        var executeRule=ActionButton("Run action",async () =>
        {
            var op = mode.SelectedIndex switch {0=>"validate",4=>"uninstall",5=>"backup",6=>"restore",_=>"install"};
            List<string> args = ["rules",(string)agent.SelectedItem,MaintenanceScope.CheckPath(root.Text.Trim()),op];
            if (op=="restore") args.Add(Guid.ParseExact(receipt.Text.Trim(),"N").ToString("N"));
            if (op!="validate")
            {
                if (!await Confirm(string.Join("\n",args))) return;
                args.Add("--apply");
            }
            var ok = await Command("Plugin",args.ToArray());
            if (!ok) { validations.Remove(args[1]); return; }
            var detail=Outcome.Text;
            if(op=="validate" || await Command("Plugin",["rules",args[1],args[2],"validate"]))
                validations[args[1]]=(args[2],Outcome.Text);
            else validations.Remove(args[1]);
            if (op!="validate") Outcome.Text=detail+"\nValidation · "+Outcome.Text;
        });
        AutomationProperties.SetAutomationId(executeRule,"RunRule");
    }

    private StackPanel? diskList;
    private string? healthKey;

    private void RefreshHealth(StorageReport? report)
    {
        if (diskList == null) return;
        var key = $"{narrow}-{volume}-" + string.Join("|", report?.Drives.Select(d => d.ToString()) ?? []);
        if (key == healthKey) return;
        diskList.Children.Clear();
        healthKey = key;
        if (report == null) return;
        foreach (var d in report.Drives)
        {
            var body = new StackPanel { Spacing = 14 };
            var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
            var art = d.Media == "HDD" ? "HDD" : "SSD";
            title.Children.Add(new Image { Width = 62, Height = 62,
                Source = new Microsoft.UI.Xaml.Media.Imaging.SvgImageSource(new Uri($"ms-appx:///Art/{art}.svg")) });
            var captions = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            captions.Children.Add(Label(d.Model, narrow ? 16 : 21, true));
            captions.Children.Add(Label(DiskSummary(d), 14, false, 206));
            title.Children.Add(captions);
            body.Children.Add(title);
            var metrics = new Grid { RowSpacing=8, ColumnSpacing=8 };
            ResetGrid(metrics,narrow ? 2 : 4);
            void Metric(string caption,string value,bool alert=false)
            {
                var cell = new StackPanel { Spacing = 6 };
                cell.Children.Add(Label(caption,13,false,205));
                var number = Label(value,19,true);
                number.Foreground = alert ? new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(255,210,210,210)) : Accent();
                cell.Children.Add(number);
                var tile = new Border { Child=cell, Background=Gray(30), Padding=new Thickness(14),CornerRadius=new CornerRadius(14) };
                int index=metrics.Children.Count, columns=metrics.ColumnDefinitions.Count;
                if (index%columns==0) metrics.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
                Grid.SetRow(tile,index/columns);
                Grid.SetColumn(tile,index%columns);
                metrics.Children.Add(tile);
            }
            Metric("Temperature", Unit(d.Temperature," °C"));
            Metric("Power-on hours",Unit(d.Hours,""));
            if (d.Ata is { } ata)
            {
                Metric("Reallocated", Unit(ata.Reallocated,""),ata.Reallocated>0);
                Metric("Pending", Unit(ata.Pending,""),ata.Pending>0);
                Metric("Uncorrectable",Unit(ata.Uncorrectable,""),ata.Uncorrectable>0);
                Metric("Lifetime CRC",Unit(ata.CrcErrors,""));
                Metric("Failure predicted",ata.PredictedFailure ? "Yes" : "No",ata.PredictedFailure);
            }
            else
            {
                Metric("Life used",Unit(d.Wear,"%"),d.Wear>=100);
                Metric("Host writes",d.HostWriteBytes is long written ? $"\u2066{written / 1e12:N3} TB\u2069" : "—");
                Metric("Media errors",Unit(d.MediaErrors,""),d.MediaErrors>0);
                Metric("Critical warning",d.CriticalWarning is int flags ? $"0x{flags:X2}" : "—",d.CriticalWarning>0);
            }
            if (d.ReadErrors != null || d.WriteErrors != null)
            {
                Metric("Read errors",Unit(d.ReadErrors,""));
                Metric("Write errors",Unit(d.WriteErrors,""));
            }
            int gap = metrics.ColumnDefinitions.Count - metrics.Children.Count % metrics.ColumnDefinitions.Count;
            if (gap < metrics.ColumnDefinitions.Count)
                Grid.SetColumnSpan((FrameworkElement)metrics.Children.Last(), gap + 1);
            body.Children.Add(metrics);
            body.Children.Add(Label(d.Source,13,false,190));
            diskList.Children.Add(new Border { Background=Gray(43), CornerRadius=new CornerRadius(24),
                Padding=new Thickness(narrow?12:22),Child=body });
        }
        if (volume.Length>0) diskList.Children.Add(Label("Used space"+"   "+volume));
    }

    private void StorageForm()
    {
        diskList = Put(new StackPanel { Spacing=14 });
        healthKey = null;
        RefreshHealth(current?.Storage);
        Put(Label("Rated TBW unavailable"));
        var expander = Put(new Expander { Header="Conversation junction migration", HorizontalAlignment=HorizontalAlignment.Stretch });
        var panel = new StackPanel { Spacing=10 };
        var source = new TextBox { Header="Original conversations on G" };
        var destination = new TextBox { Header="New destination on G" };
        var receipt = new TextBox { Header="Rollback receipt" };
        panel.Children.Add(source); panel.Children.Add(destination); panel.Children.Add(receipt);
        foreach (var op in new[]{"migrate","rollback"})
        {
            var b = ActionButton(op=="migrate"?"Review migration":"Rollback",async () =>
            {
                var target = op=="migrate" ? MaintenanceScope.CheckPath(destination.Text.Trim()) : Guid.ParseExact(receipt.Text.Trim(),"N").ToString("N");
                var original = source.Text.Trim();
                if (await Confirm($"{op}\n{original}\n{target}\n" + "Backup retained."))
                    await Command("Storage",[op,original,target,"--apply"]);
            });
            ToolsPanel.Children.Remove(b);
            panel.Children.Add(b);
        }
        expander.Content=panel;
    }

    private void ActivityForm()
    {
        activityItems = new ActivityLog(DataRoot).Read();
        var search = Field("Search events");
        var category = Choice("Category",["All","Optimizer","Monitoring","Process","Storage","Configuration","Recovery","Optimization","Plugin"]);
        var level = Choice("Severity",["All","Info","Warning","Error"]);
        var start = Put(new CalendarDatePicker { Header="From" });
        var end = Put(new CalendarDatePicker { Header="To" });
        groupStart = 1;
        Fold("Filter events", "\uE71C");
        filter = e => (category.SelectedIndex == 0 || e.Category == (string)category.SelectedItem) &&
            (level.SelectedIndex == 0 || e.Severity == (string)level.SelectedItem) &&
            (start.Date == null || e.Time.LocalDateTime.Date >= start.Date.Value.Date) &&
            (end.Date == null || e.Time.LocalDateTime.Date <= end.Date.Value.Date) &&
            e.Detail.Contains(search.Text,StringComparison.OrdinalIgnoreCase);
        search.TextChanged += (_,_) => RenderActivity();
        category.SelectionChanged += (_,_) => RenderActivity();
        level.SelectionChanged += (_,_) => RenderActivity();
        start.DateChanged += (_,_) => RenderActivity();
        end.DateChanged += (_,_) => RenderActivity();
        limit = 60;
        ActionButton("Show more", () => { limit += 60; RenderActivity(); return Task.CompletedTask; });
        ActionButton("Export filtered events", () =>
        {
            var path = MaintenanceScope.CheckPath(Path.Combine(DataRoot,$"events-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}.json"));
            Directory.CreateDirectory(DataRoot);
            using var file = File.Open(path,FileMode.CreateNew);
            JsonSerializer.Serialize(file,activityItems.Where(filter!));
            Outcome.Text = path;
            return Task.CompletedTask;
        });
        ActionButton("Clear history",async () =>
        {
            if (!await Confirm("Clear all events including errors?")) return;
            new ActivityLog(DataRoot).Clear();
            activityItems=[];
            RenderActivity();
        });
        Fold("History tools", "\uE896");
    }

    private void RenderActivity()
    {
        if (filter == null || page != "activity") return;
        var rows = activityItems.Where(filter).Take(limit).Select(e =>
            ($"{e.Time.LocalDateTime:g}   ·   {e.Category}   ·   {e.Severity}", e.Detail)).ToList();
        if (rows.Count==0) rows.Add(("No events found",""));
        UpdateRows(rows);
    }
}
