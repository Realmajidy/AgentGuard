using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Contracts.Protocol;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;

namespace AgentGuard.UI;

public sealed partial class MainWindow
{
    private TextBlock? discovery;
    private ContextReport? report;
    private CancellationTokenSource? scanning;
    private string? selectedProject;
    private readonly Dictionary<string,string> footprints=new();
    private readonly Dictionary<string,(string Path,string Result)> validations=new(StringComparer.OrdinalIgnoreCase);
    private string RuleStatus(string agent) => validations.TryGetValue(agent, out var item)
        ? $"Last rule check · {item.Result}  ·  {item.Path}" : "Rule status · Not checked this session";

    private void SetupForm()
    {
        var header = Put(new Grid { Background=Gray(39),CornerRadius=new CornerRadius(18),Padding=new Thickness(22) });
        var copy = new StackPanel { Spacing=10, VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,narrow?0:250,0) };
        var title=Label("Automatic token reduction",23,true);
        title.Foreground=Accent();
        copy.Children.Add(title);
        copy.Children.Add(Label("Filter repetitive terminal logs in Codex and Antigravity. Connect a project once in Token Guardian, then work as usual.",15,false,202));
        header.Children.Add(copy);
        if (!narrow) header.Children.Add(new Image { Width=230, Height=116,HorizontalAlignment=HorizontalAlignment.Right,
            Source=new Microsoft.UI.Xaml.Media.Imaging.SvgImageSource(new Uri("ms-appx:///Art/Watch.svg")) });
        var intro = Toolbar();
        Tool(intro,"Explore without setup","SkipSetup",()=>Go("home"));
        Tool(intro,"Open Token Guardian","StartPlayground",()=>Go("optimizer"),true);
        Put(Label("01    Detect AI agents",19,true));
        discovery=Put(Label("",15,false,205));
        RefreshSetup();
        var roots=Field("02    Project folders · one absolute local path per line (optional)",string.Join("\r\n",preferences.ProjectRoots??[]),true);
        var profile=Choice("03    Default filtering profile",Optimizer.Profiles,DefaultProfile);
        Put(Label("Conservative keeps more output. Balanced preserves diagnostics and the last 30 lines. Aggressive trims plain text too. Fine-tune Custom in Token Guardian.",14,false,186));
        var enabled=Put(new CheckBox { Content="04    Monitor agents and drives",IsChecked=preferences.MonitoringEnabled });
        Put(Label("Watching a folder never approves file changes. Automatic maintenance requires explicit file paths in Settings.",14,false,186));
        var finish=ActionButton("Finish setup and view report",async ()=>
        {
            var paths=roots.Text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            foreach(var path in paths)
                if(!Directory.Exists(MaintenanceScope.CheckPath(path))) throw new DirectoryNotFoundException(path);
            var choice=(string)profile.SelectedItem;
            if (!await Save(preferences with { SetupComplete=true, Profile=choice,ProjectRoots=paths.Length==0?null:paths,
                MonitoringEnabled=enabled.IsChecked==true })) return;
            draftProfile=choice;
            selectedProject=paths.FirstOrDefault();
            if (enabled.IsChecked==true && current==null && !connecting) StartOrShow();
            if (selectedProject!=null) { Navigate("projects"); await RunScan(selectedProject,false); }
            else Navigate("center");
        });
        AutomationProperties.SetAutomationId(finish,"FinishSetup");
        finish.Background=Accent();finish.Foreground=Gray(16);
    }

    private void RefreshSetup()
    {
        if (discovery!=null) discovery.Text=current?.Monitoring is { } data
            ? string.Join("      ",data.Agents.Select(a=>$"{a.Name} · {AgentState(a)}"))
            : "Start monitoring from the top bar to detect Codex and Antigravity.";
        UpdateRows([]);
    }

    private void ScanForm()
    {
        Put(Label("Smart Context Manager",21,true));
        Put(Label("Estimate project size from text-file metadata. Review generated files, large logs, dependencies and duplicate content without editing your project.",14,false,200));
        var paths=(preferences.ProjectRoots??[]).Concat(current?.Automation?.Projects??[]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var choose=Choice("Watched and discovered projects",["Enter a folder",..paths]);
        var path=Field("Project folder (absolute local path)",selectedProject??paths.FirstOrDefault());
        AutomationProperties.SetAutomationId(path,"ProjectPath");
        choose.SelectionChanged+=(_,_)=>{if(choose.SelectedIndex>0) path.Text=(string)choose.SelectedItem;};
        var hashes=Put(new CheckBox { Content="Verify duplicates by SHA-256 · reads up to 8 MiB of same-size candidates" });
        var bar=Toolbar();
        Tool(bar,"Scan project","RunScan",()=>RunScan(path.Text.Trim(),hashes.IsChecked==true),true);
        Tool(bar,"Cancel","CancelScan",()=>{scanning?.Cancel();return Task.CompletedTask;});
        Tool(bar,"Watch this folder","Watch",async ()=>
        {
            var root=MaintenanceScope.CheckPath(path.Text.Trim());
            if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
            await Save(preferences with { ProjectRoots=(preferences.ProjectRoots??[]).Append(root).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() });
        });
        if (report is { } r)
        {
            Put(Label(r.Root,17,true));
            Put(Label($"{r.Files:N0} files   ·   {r.TextBytes:N0} recognized text bytes   ·   ≈ {r.TextBytes/4:N0} context tokens",16));
            var savings=Put(Label($"Potential reduction   ≈ {r.Avoidable/4:N0} tokens   ·   {Ratio(r.TextBytes,r.TextBytes-r.Avoidable)}",21,true));
            savings.Foreground=Accent();
            Put(Label($"{(r.Partial?"Partial scan · ":"")}{r.Sensitive} sensitive names skipped · {r.HashedBytes:N0} bytes hashed · estimates assume all recognized text is included at 4 bytes/token. No savings recorded.",13,false,190));
            Put(Label(string.Join("    /    ",r.Languages),14));
            var tools=Toolbar();
            Tool(tools,"Copy context rules","CopyRules",()=>
            {
                CopyText("Review before including these project paths in the prompt:\n"+string.Join("\n",r.RecommendedRules));
                Outcome.Text="Copied advisory patterns. No files changed.";return Task.CompletedTask;
            }).IsEnabled=r.RecommendedRules.Length>0;
            Tool(tools,"Review integrations","ManageRules",()=>Go("integrations"));
            Tool(tools,"View advice","Advice",()=>Go("center"));
            groupStart=ToolsPanel.Children.Count;
            Put(Label(string.Join("\n",r.RecommendedRules.Take(100)),14));
            Fold($"Suggested exclusions · {r.RecommendedRules.Length:N0} (up to 100 shown)","\uE8B7");
            foreach(var collection in new[]{r.Suggestions,r.Large})
            {
                var files=Label(string.Join("\n",collection.Take(60).Select(f=>$"{f.Bytes:N0} B   ·   {f.Path}   ·   {f.Reason}")),14);
                files.IsTextSelectionEnabled=true;
                Put(files);
                Fold((collection==r.Large?"Large files":"Review before including")+$" · {collection.Length:N0} (up to 60 shown)","\uE721");
            }
        }
        else ActionButton("Manage watched folders",()=>Go("settings"));
    }

    private async Task RunScan(string root,bool hashes)
    {
        if (scanning!=null) return;
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        scanning=cts;
        Outcome.Text="Scanning file metadata…";
        try
        {
            var found=await Task.Run(()=>ContextScan.Analyze(root,hashes,cts.Token),cts.Token);
            report=found;
            selectedProject=root;
            if (page=="projects") { BuildTools(); Scroll.ChangeView(null,0,null,true); }
        }
        catch(OperationCanceledException) { if (page=="projects") Outcome.Text="Scan cancelled."; }
        finally {scanning=null;}
    }

    private IEnumerable<(string,string,string)> Advice()
    {
        if (report is { } r && r.Avoidable>0) yield return ("Project context",$"{r.Suggestions.Length:N0} files to review · ≈ {r.Avoidable/4:N0} potentially avoidable tokens.","projects");
        if (current?.Monitoring is { } m)
        {
            foreach(var a in m.Alerts.Take(2)) yield return ("High write rate",$"{a.Agent} reached {Rate(a.MbPerMinute)} at {a.Detected.LocalDateTime:t}. Check its processes.","agents");
            foreach(var a in m.Agents.Where(a=>a.WalBytes>0))
                yield return ("Database review",$"{a.Name} has {Size(a.WalBytes)} of WAL files. Inspect before considering maintenance.","disks");
        }
        if (current?.Storage?.Drives.Any(d=>d.Health is "Warning" or "Unhealthy" || d.CriticalWarning>0)==true)
            yield return ("Storage warning","Check the affected drive before making changes.","disks");
        if (totals is { Runs:>0 } stats && stats.Bytes.Bypassed>0)
            yield return ("Protected formats",$"{stats.Bytes.Bypassed:N0} streams were preserved. Review the input type and filter profile.","optimizer");
        foreach(var rule in validations.Where(kv=>kv.Value.Result=="Missing or outdated"))
            yield return ("Project rules", $"{rule.Key} rules need review in {rule.Value.Path}.","integrations");
        if (report==null) yield return ("Project scan","Scan a project to see which files could be left out of prompts.","projects");
        if (totals?.Runs is null or 0) yield return ("First optimization","Connect a project in Token Guardian for automatic log filtering.","optimizer");
        if (current==null) yield return ("Monitoring offline","Start monitoring from the top bar to see agent and storage recommendations.","agents");
        if (current?.Automation is { Issue:not null } auto) yield return ("Maintenance suspended",auto.Issue,"automation");
    }

    private string? adviceKey;
    private void CenterForm() { adviceKey=null; RenderCenter(); }
    private void RenderCenter()
    {
        var items=Advice().ToArray();
        string key=string.Join("|",items.Select(i=>i.Item2));
        if (adviceKey==key) return;
        adviceKey=key;
        ToolsPanel.Children.Clear();
        Put(Label("Review each suggestion before taking action. Scans and previews do not modify any files.",15,false,198));
        if(items.Length==0) Put(Label("No new recommendations from available data.",18,true));
        foreach(var (title,detail,destination) in items)
        {
            Put(Label(title,18,true));
            Put(Label(detail));
            ActionButton("Open "+Section(destination).Title+"  →",()=>Go(destination));
        }
        var buttons=Toolbar();
        Tool(buttons,"Automation","Automation",()=>Go("automation"));
        Tool(buttons,"Write alerts","Alerts",()=>Go("alerts"));
        Tool(buttons,"Manage integrations","Integrations",()=>Go("integrations"));
        UpdateRows([]);
    }

    private static string Size(long? bytes)=>bytes is long value?$"{value/1e6:N2} MB":"Unavailable";
    private static string Percent(double? value)=>value is double n?$"{n:N1}%":"—";
    private string Inspector(AgentInfo agent, MonitoringSnapshot data)
    {
        var visible=data.Processes.Where(p=>p.Agent==agent.Name).ToArray();
        var oldest=visible.Length==0?null:(TimeSpan?)(data.Sampled-DateTimeOffset.FromFileTime(visible.Min(p=>p.Created)));
        double? cpu=visible.Length>0 && visible.All(p=>p.CpuPercent.HasValue)?visible.Sum(p=>p.CpuPercent):null;
        long? ram=visible.Length>0 && visible.All(p=>p.WorkingSet.HasValue)?visible.Sum(p=>p.WorkingSet):null;
        return $"{(visible.Length<agent.RunningCount?"Partial · ":"")}CPU {Percent(cpu)}   ·   RAM {Size(ram)}   ·   Oldest process {oldest?.ToString(@"d\.hh\:mm\:ss")??"—"}\n"+
            $"Process lifetime reads {visible.Sum(p=>p.Reads/1e6):N2} MB   ·   writes {visible.Sum(p=>p.Writes/1e6):N2} MB\n"+
            footprints.GetValueOrDefault(agent.Name,"Use Inspect storage to measure known cache, logs and databases.")+"\n"+RuleStatus(agent.Name);
    }

    private void InspectorForm()
    {
        var bar=Toolbar();
        Tool(bar,"Processes","Processes",()=>Go("processes"));
        Tool(bar,"Validate integration","ValidateAgent",()=>Go("integrations"));
        Tool(bar,"Inspect storage","InspectStorage",async ()=>
        {
            if (current?.Monitoring is not { } data) throw new InvalidOperationException("Start monitoring first.");
            foreach(var item in data.Agents)
                footprints[item.Name]=await Task.Run(()=>MeasureStorage(item.Home));
            if(page=="agents") RenderPage();
        },true);
    }

    private static string MeasureStorage(string? root)
    {
        if (root==null || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\") || root.Length<4) return "No local profile detected.";
        try
        {
            foreach(var parent in Ancestors(new DirectoryInfo(root)))
                if(parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return "Linked profile skipped.";
            long log=0,cache=0,db=0;
            int left=3000;
            var queue=new Queue<(DirectoryInfo Dir,int Depth,string Type)>();
            queue.Enqueue((new(root),0,""));
            while(left>0 && queue.TryDequeue(out var current))
            {
                foreach(var entry in current.Dir.EnumerateFileSystemInfos())
                {
                    if(--left<=0) break;
                    if(entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                    if(entry is DirectoryInfo sub)
                    {
                        var name=sub.Name.ToLowerInvariant();
                        if(current.Depth<4 && (current.Type.Length>0 || name is "antigravity" or "cache" or ".cache" or "logs" or "log" or "conversations"))
                            queue.Enqueue((sub,current.Depth+1,name is "cache" or ".cache"?"cache":name is "log" or "logs"?"log":current.Type));
                    }
                    else if(entry is FileInfo file)
                    {
                        if(current.Type=="cache") cache+=file.Length;
                        else if(current.Type=="log" || file.Extension==".log") log+=file.Length;
                        else if(file.Extension is ".db" or ".sqlite") db+=file.Length;
                    }
                }
            }
            return $"Known paths{(left<=0?" (partial)":"")} · Cache {Size(cache)}   ·   Logs {Size(log)}   ·   Databases {Size(db)}";
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException) {return "Storage inspection unavailable.";}
        static IEnumerable<DirectoryInfo> Ancestors(DirectoryInfo? dir) {while(dir!=null){yield return dir;dir=dir.Parent;}}
    }
}
