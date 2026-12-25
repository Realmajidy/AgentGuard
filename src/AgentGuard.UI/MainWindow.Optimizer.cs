using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace AgentGuard.UI;

public sealed partial class MainWindow
{
    private TextBox? draftBox;
    private string draft="";
    private string? draftProfile, savedDraft, savedResult;
    private const string DemoStart="info Restoring cached packages for this example";
    private string DefaultProfile => preferences.Profile ?? (preferences.TokenLines==200 ? "Balanced" : "Custom");

    private void RememberDraft()
    {
        if (draftBox == null) return;
        draft = draftBox.Text;
        draftBox = null;
    }

    private Task Go(string key) { Navigate(key); return Task.CompletedTask; }

    private static void CopyText(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    private static string Ratio(long input,long output) => input<=0 ? "—" : $"{100.0*(input-output)/input:N1}%";
    private string Cost(long savings) => preferences.PricePerMillion is decimal price
        ? $"≈ USD {price * (savings / 4m) / 1000000m:N5}" : "Set a price in Settings";

    private StackPanel Toolbar() => Put(new StackPanel { Orientation=narrow ? Orientation.Vertical : Orientation.Horizontal,Spacing=10 });
    private Button Tool(StackPanel bar,string label,string id,Func<Task> run,bool primary=false)
    {
        var b = ActionButton(label,run);
        ToolsPanel.Children.Remove(b);
        bar.Children.Add(b);
        AutomationProperties.SetAutomationId(b,id);
        if (primary) { b.Background=Accent(); b.Foreground=Gray(16); }
        return b;
    }

    private void Playground()
    {
        HookForm();
        Put(Label("Token Playground",22,true));
        Put(Label("Compare terminal output locally before sharing it with an agent. Recognized code and JSON pass through unchanged. Nothing is sent to a provider.",14,false,190));
        var profile = Choice("Optimization profile",Optimizer.Profiles,draftProfile ?? DefaultProfile);
        AutomationProperties.SetAutomationId(profile,"Profile");
        var custom = Put(new StackPanel { Orientation=Orientation.Horizontal,Spacing=12 });
        var saved = Optimizer.FromSettings(preferences);
        var lines = new TextBox { Header="Ordinary lines",Width=158,Text=saved.MaxLines.ToString() };
        var tail = new TextBox { Header="Always keep last",Width=158,Text=saved.Tail.ToString() };
        custom.Children.Add(lines); custom.Children.Add(tail);
        var hint=Put(Label("",14,false,200));
        var toolbar=Toolbar();
        var compare=Put(new Grid { ColumnSpacing=14,RowSpacing=10 });
        ResetGrid(compare,narrow?1:2);
        compare.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        compare.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        TextBox Editor(string title,string id,bool output)
        {
            var editor=new TextBox { AcceptsReturn=true,TextWrapping=TextWrapping.NoWrap,
                IsReadOnly=output, Header=title, Height=narrow?188:247,FontFamily=new FontFamily("Consolas"),
                FontSize=14,Padding=new Thickness(14),CornerRadius=new CornerRadius(14),
                PlaceholderText=output?"Your preview will appear here":"Paste terminal output or try the example" };
            ScrollViewer.SetVerticalScrollBarVisibility(editor,ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(editor,ScrollBarVisibility.Auto);
            AutomationProperties.SetAutomationId(editor,id);
            Grid.SetColumn(editor,output&&!narrow?1:0);
            Grid.SetRow(editor,output&&narrow?1:0);
            compare.Children.Add(editor);
            return editor;
        }
        var original=Editor("Original context","Original",false);
        draftBox=original;
        original.Text=draft;
        var optimized=Editor("Optimized context","Optimized",true);
        var summary=Put(Label("",17,true));
        AutomationProperties.SetAutomationId(summary,"Comparison");
        AutomationProperties.SetLiveSetting(summary,AutomationLiveSetting.Polite);
        var bars=Put(new StackPanel { Spacing=6 });
        var details=Put(Label("",14,false,195));
        var controls=Toolbar();
        var diagnosticText = new TextBlock { TextWrapping=TextWrapping.Wrap, IsTextSelectionEnabled=true,FontFamily=new FontFamily("Consolas") };
        var diagnostics = Put(new Expander { Header="Diagnostics",Content=diagnosticText,HorizontalAlignment=HorizontalAlignment.Stretch });
        ContextResult? result=null;
        int revision=0;
        FilterOptions Options()
        {
            string key=(string)profile.SelectedItem;
            if (key!="Custom") return Optimizer.Options(key,0,0);
            return Optimizer.Options(key,int.Parse(lines.Text),int.Parse(tail.Text));
        }
        var copy=Tool(controls,"Copy optimized output","CopyOutput",async () =>
        {
            if (result==null) return;
            var input=original.Text;
            var snapshot=result;
            CopyText(snapshot.Text);
            Outcome.Text="Copied to the Windows clipboard.";
            if (input.StartsWith(DemoStart) || !preferences.RecordEfficiency || snapshot.Bytes.Saved <= 0 || input==savedDraft && savedResult==snapshot.Text) return;
            await new EfficiencyStore(DataRoot).RecordAsync(snapshot.Bytes,lifetime.Token);
            savedDraft=input; savedResult=snapshot.Text;
            Log("Optimizer",$"{snapshot.Bytes.InputBytes:N0} → {snapshot.Bytes.OutputBytes:N0} bytes");
            await RefreshExtras();
        },true);
        var compareMode=Tool(controls,"Focus output","Compare",() =>
        {
            bool focus=original.Visibility==Visibility.Visible;
            original.Visibility=ShowWhen(!focus);
            Grid.SetColumn(optimized,narrow||focus?0:1);
            Grid.SetColumnSpan(optimized,focus&&!narrow?2:1);
            ((Button)controls.Children[1]).Content=focus?"Compare side by side":"Focus output";
            return Task.CompletedTask;
        });
        void Reset()
        {
            revision++;
            result=null; optimized.Text=""; copy.IsEnabled=false; compareMode.IsEnabled=false;
            original.Visibility=Visibility.Visible; Grid.SetColumn(optimized,narrow?0:1);Grid.SetColumnSpan(optimized,1);
            compareMode.Content="Focus output";
            custom.Visibility=ShowWhen(profile.SelectedIndex==3);
            draftProfile=(string)profile.SelectedItem;
            hint.Text=profile.SelectedIndex switch
            {
                0=>"Recognized logs only · 500 lines · preserve the final 60",
                1=>"Recognized logs only · 200 lines · preserve the final 30",
                2=>"Treat plain text as a log · 60 lines · preserve the final 6. Review before copying.",
                _=>"Treat plain text as a log. The line limit never discards recognized diagnostics."
            };
            summary.Text="Ready to compare";
            summary.Foreground=InputTone();
            Outcome.Text=details.Text=diagnosticText.Text="";
            bars.Children.Clear();
            diagnostics.Visibility=Visibility.Collapsed;
        }
        async Task Preview()
        {
            var text=original.Text;
            summary.Text="Analyzing locally…";
            int request=++revision;
            FilterOptions options;
            try {options=Options();} catch {summary.Text="Check the profile limits.";throw;}
            var token=lifetime.Token;
            ContextResult value;
            try {value=await Task.Run(()=>Optimizer.PreviewAsync(text,options,token),token);}
            catch {if(request==revision) summary.Text="Unable to preview this input.";throw;}
            if (request!=revision || draftBox!=original) return;
            result=value;
            var b=value.Bytes;
            optimized.Text=value.Text;
            summary.Text=$"{b.InputBytes:N0} → {b.OutputBytes:N0} bytes    ·    {Ratio(b.InputBytes,b.OutputBytes)} smaller    ·    ≈ {b.EstimatedTokens:N0} tokens saved";
            bars.Children.Clear();
            foreach(var pair in new[]{(100d,InputTone()),(100d*b.OutputBytes/b.InputBytes,Accent())})
                bars.Children.Add(new ProgressBar { Value=pair.Item1,Foreground=pair.Item2,Height=7 });
            details.Text=$"≈ {b.InputBytes/4:N0} → {b.OutputBytes/4:N0} tokens   ·   {b.Repeated:N0} repeats   ·   {b.Omitted:N0} omitted   ·   {Cost(b.Saved)}\n"+
                (b.Bypassed>0?"Format protected. Input preserved. ":b.Saved==0?"No safe reduction found. ":"")+
                (text.StartsWith(DemoStart)?"Example excluded from analytics. ":"")+"Estimates use 4 UTF-8 bytes per token.";
            diagnostics.Visibility=ShowWhen(value.Diagnostics.Length>0);
            diagnostics.Header=$"Diagnostic lines · {value.Diagnostics.Length} shown (up to 100)";
            diagnosticText.Text=string.Join("\n",value.Diagnostics);
            copy.IsEnabled=compareMode.IsEnabled=true;
        }
        Tool(toolbar,"Optimize context","Preview",Preview,true);
        Tool(toolbar,"Try example","Example",async () =>
        {
            if (original.Text.Length>0 && !original.Text.StartsWith(DemoStart) && !await Confirm("Replace your current input with an example?")) return;
            original.Text=string.Join("\r",Enumerable.Repeat(DemoStart,60))+
                "\rwarning CS0168: Unused variable in Parser.cs"+
                "\r"+string.Join("\r",Enumerable.Repeat("info Checking dependencies · unchanged",50))+
                "\rerror CS1002: Missing semicolon in Parser.cs:42:8"+
                "\r"+string.Join("\r",Enumerable.Range(1,30).Select(i=>$"PASS   parser.test.{i:00}"))+
                "\rBuild failed · 1 error · 1 warning";
            await Preview();
        });
        Tool(toolbar,"Clear","ClearInput",()=>{ original.Text=""; savedDraft=savedResult=null; Reset();return Task.CompletedTask; });
        ActionButton("Use this profile for automatic filtering and the CLI",async ()=>
        {
            var o=Options();
            await Save(preferences with { Profile=(string)profile.SelectedItem,TokenLines=o.MaxLines, TokenTail=o.Tail });
        });
        Put(Label("Pipe logs to ag.cmd sanitize --summary or use ag.cmd run -- with a trusted executable. Only wrapped output and copied comparisons count. AgentGuard cannot intercept private chats.",14,false,186));
        original.TextChanging+=(_,_)=>Reset();
        profile.SelectionChanged+=(_,_)=>Reset();
        lines.TextChanged+=(_,_)=>Reset();
        tail.TextChanged+=(_,_)=>Reset();
        Reset();
    }
}
