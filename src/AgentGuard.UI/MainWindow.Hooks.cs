using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Storage;
using Microsoft.UI.Xaml.Automation;

namespace AgentGuard.UI;

public sealed partial class MainWindow
{
    private static string Usage(HookUsage? h) => h == null ? "No automatic reductions recorded" :
        $"{h.Runs:N0} filtered Â· â‰ˆ {(h.Input-h.Output)/4:N0} tokens saved Â· {Ratio(h.Input,h.Output)} smaller Â· {h.LastUtc.LocalDateTime:g}";

    private Microsoft.UI.Xaml.Controls.TextBlock? hookStats;
    private void RefreshHookStats()
    {
        if (page=="optimizer" && hookStats!=null)
            hookStats.Text=preferences.PauseOptimization ? "Filtering paused in Settings" : !preferences.RecordEfficiency ? "Usage recording disabled" :
                "All projects   /   Codex   Â·   "+Usage(totals?.Codex)+"\nAntigravity   Â·   "+Usage(totals?.Antigravity);
    }

    private void HookForm()
    {
        Put(Label("Automatic log filtering",22,true));
        var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        bool Installed(string relative,string client)
        {
            try
            {
                var path=Path.Combine(home,relative);
                if (new FileInfo(path) is not {Exists:true, Length:<65536}) return false;
                var text=File.ReadAllText(path);
                return text.Contains("AgentGuard.Daemon",StringComparison.OrdinalIgnoreCase) &&
                    text.Contains(" hook "+client+" ",StringComparison.OrdinalIgnoreCase);
            }
            catch(IOException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }
        var userCodex=Installed(@".codex\hooks.json","codex");
        var userGoogle=Installed(@".gemini\config\hooks.json","antigravity");
        Put(Label($"User hooks    Â·    Codex {(userCodex?"configured":"not detected")}    Â·    Antigravity {(userGoogle?"configured":"not detected")}",15,true));
        Put(Label("User hooks cover current and future projects. Review the exact commands in Codex Settings > Hooks. File detection does not verify approval or provider savings.",14,false,205));
        var userActions=Toolbar();
        async Task ManageUser(string mode)
        {
            var question = mode == "enable"
                ? "Add or update AgentGuard entries in your Codex and Antigravity user hook files?\n" + home
                : "Remove AgentGuard entries from your Codex and Antigravity user hook files?\n" + home;
            if (!await Confirm(question)) return;
            var result=new WorkspaceHooks(DataRoot,DaemonExecutable()).ManageUser(home,mode);
            if (page=="optimizer") BuildTools();
            Outcome.Text=result;
        }
        Tool(userActions,"Enable user hooks","EnableUserHooks",()=>ManageUser("enable"),true);
        Tool(userActions,"Remove user hooks","RemoveUserHooks",()=>ManageUser("disable"));
        Put(Label("Existing unrelated entries in hook files are preserved. Files that are not valid AgentGuard JSON are never modified.",13,false,190));
        var paths=(preferences.ProjectRoots??[]).Concat(current?.Automation?.Projects??[]).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length>0)
        {
            var projects=Choice("Detected projects",paths,selectedProject);
            projects.SelectionChanged+=(_,_)=>{selectedProject=projects.SelectedItem as string; BuildTools();};
        }
        var folder=Field("Project folder",selectedProject??paths.FirstOrDefault()??Environment.CurrentDirectory);
        AutomationProperties.SetAutomationId(folder,"HookFolder");
        var actions=Toolbar();
        var status=Put(Label("",14,true));
        Task Manage(string mode)
        {
            try
            {
                selectedProject=folder.Text.Trim();
                if (mode=="disable" && preferences.HookProjects?.Contains(selectedProject,StringComparer.OrdinalIgnoreCase)==true)
                    throw new InvalidOperationException("Remove this folder from automatic repair in Settings first.");
                status.Text=new WorkspaceHooks(DataRoot,DaemonExecutable()).Manage(selectedProject,mode);
            }
            catch(Exception ex) { status.Text=ex.Message; }
            return Task.CompletedTask;
        }
        Tool(actions,"Enable or repair","EnableHooks",()=>Manage("enable"),true);
        Tool(actions,"Check status","HookStatus",()=>Manage("status"));
        Tool(actions,"Remove hooks","RemoveHooks",()=>Manage("disable"));
        Tool(actions,"Analytics","HookAnalytics",()=>Go("analytics"));
        folder.TextChanged+=(_,_)=>status.Text="Check this folder to see its configuration.";
        _=Manage("status");
        Put(Label("AgentGuard adds its own entries to .codex/hooks.json and .agents/hooks.json and preserves unrelated hooks. Each client must approve the connection.",13,false,190));
        hookStats=Put(Label("",14,false,215));
        RefreshHookStats();
    }
}
