using AgentGuard.Infrastructure.Storage;
using AgentGuard.Contracts.Protocol;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation;

namespace AgentGuard.UI;

public sealed partial class MainWindow
{
    private SolidColorBrush InputTone() => Gray(151);
    private int period=7;
    private string? trendKey;
    private StackPanel? chart;
    private TextBlock? chartCaption;
    private ComboBox? range;

    private void BuildChart(StackPanel parent)
    {
        var heading=new Grid();
        heading.Children.Add(Label("Token reduction",19,true));
        range=new ComboBox { ItemsSource=new[]{"Today","7 days","30 days"},SelectedIndex=period==1?0:period==7?1:2,
            HorizontalAlignment=HorizontalAlignment.Right,MinWidth=106 };
        AutomationProperties.SetName(range,"History range");
        heading.Children.Add(range);
        parent.Children.Add(heading);
        var legend=Label("Daily input and optimized output · local time",13,false,190);
        parent.Children.Add(legend);
        chart=new StackPanel { Spacing=8 };
        parent.Children.Add(chart);
        chartCaption=Label("",13,false,195);
        parent.Children.Add(chartCaption);
        range.SelectionChanged+=(_,_)=>{
            period=range.SelectedIndex switch {0=>1,1=>7,_=>30};
            trendKey=null;
            DrawTrend();
        };
        trendKey=null;
        DrawTrend();
    }

    private DailyUsage[] Days()
    {
        var today=DateOnly.FromDateTime(DateTime.Now);
        return (totals?.Days??[]).Where(d=>d.Day<=today && d.Day>today.AddDays(-period)).ToArray();
    }

    private void DrawTrend()
    {
        if (chart==null || chartCaption==null) return;
        string key=$"{DateTime.Today.Ticks}-{totals?.Runs}-{period}-{narrow}";
        if (key==trendKey) return;
        trendKey=key;
        chart.Children.Clear();
        var days=Days();
        if (days.Length==0)
        {
            var empty=new StackPanel { Spacing=7,Padding=new Thickness(16),Background=Gray(26),CornerRadius=new CornerRadius(14) };
            var title=Label("Your first comparison starts here",17,true);
            title.Foreground=InputTone();
            empty.Children.Add(title);
            empty.Children.Add(Label("Paste a build log and compare profiles. Copy the result to record it, or use the CLI.",14,false,192));
            var button=new Button { Content="Open Token Playground  →",Style=(Style)Shell.Resources["Pill"] };
            button.Click+=(_,_)=>Navigate("optimizer");
            empty.Children.Add(button);
            chart.Children.Add(empty);
            chartCaption.Text=preferences.RecordEfficiency?"No recorded runs in this range.":"Recording disabled in Settings.";
            return;
        }
        var grid=new Grid { ColumnSpacing=period==30?2:8, Height=130 };
        ResetGrid(grid,period);
        double peak=Math.Max(1L,days.Max(d=>d.Input));
        for (int i=0;i<period;i++)
        {
            var date=DateOnly.FromDateTime(DateTime.Now).AddDays(i-period+1);
            var d=days.FirstOrDefault(e=>e.Day==date);
            var col=new Grid { MaxWidth=90, VerticalAlignment=VerticalAlignment.Bottom };
            var text=d==null?$"{date:MMM d} · No samples":
                $"{date:MMM d} · {d.Runs} runs · {d.Input:N0} → {d.Output:N0} bytes · {Ratio(d.Input,d.Output)} reduced";
            if (d!=null)
            {
                var bars=new Grid { ColumnSpacing=2, Height=105 };
                ResetGrid(bars,2);
                for (int j=0;j<2;j++)
                {
                    var bar=new Border { Background=j==0?InputTone():Accent(),Height=100*(j==0?d.Input:d.Output)/peak,
                        VerticalAlignment=VerticalAlignment.Bottom,CornerRadius=new CornerRadius(4,4,0,0) };
                    Grid.SetColumn(bar,j);
                    bars.Children.Add(bar);
                }
                var point=new Button { Content=bars,HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch,
                    Padding=new Thickness(0),BorderThickness=new Thickness(0),Background=Gray(39),Margin=new Thickness(0,0,0,22) };
                AutomationProperties.SetName(point,text);
                ToolTipService.SetToolTip(point,text);
                point.Click+=(_,_)=>chartCaption.Text=text;
                col.Children.Add(point);
            }
            if (period!=30 || i%6==0 || i==29)
            {
                var tick=Label(date.ToString(period==30?"dd":"ddd"),11,false,182);
                tick.VerticalAlignment=VerticalAlignment.Bottom;
                tick.HorizontalAlignment=HorizontalAlignment.Center;
                col.Children.Add(tick);
            }
            Grid.SetColumn(col,i);
            grid.Children.Add(col);
        }
        chart.Children.Add(grid);
        var input=days.Sum(d=>d.Input);var output=days.Sum(d=>d.Output);
        chartCaption.Text=$"Gray input · White output   /   {input:N0} → {output:N0} bytes   ·   {Ratio(input,output)} reduced";
    }

    private void Overview(MonitoringSnapshot? data,StorageReport? storage)
    {
        Savings.Text=totals==null?"—":$"≈ {totals.Bytes.EstimatedTokens:N0}";
        ReductionRate.Text=totals==null?"—":Ratio(totals.Bytes.InputBytes,totals.Bytes.OutputBytes);
        if (totals is { } stats && !preferences.PauseOptimization)
        {
            var runs=(stats.Codex?.Runs??0)+(stats.Antigravity?.Runs??0);
            Protection.Text += runs>0 ? $"    ·    {runs:N0} automatic reductions" : "    ·    No automatic reductions recorded";
        }
    }

    private void AnalyticsForm()
    {
        var host=Put(new StackPanel { Spacing=14,Padding=new Thickness(20),Background=Gray(39),CornerRadius=new CornerRadius(18) });
        BuildChart(host);
        Put(Label("Local estimates use four UTF-8 bytes per token. Hooks count emitted text reductions. Client acceptance, cache reads and provider usage can differ.",14,false,190));
        var bar=Toolbar();
        Tool(bar,"Set input price","Price",()=>Go("settings"));
        Tool(bar,"Open optimizer","OptimizeLink",()=>Go("optimizer"));
    }

    private void RenderAnalytics()
    {
        DrawTrend();
        if (totals is not { } stats) { UpdateRows([("Waiting for local statistics",uiError??"")]);return; }
        var b=stats.Bytes;
        UpdateRows([
            ("Codex",Usage(stats.Codex)),
            ("Antigravity",Usage(stats.Antigravity)),
            ("Estimated text savings",$"≈ {b.EstimatedTokens:N0} tokens    ·    {Cost(b.Saved)}"),
            ("Local text reduction",$"{b.InputBytes:N0} → {b.OutputBytes:N0} bytes    ·    {b.Saved:N0} removed    ·    {Ratio(b.InputBytes,b.OutputBytes)}"),
            ("Filtering history",$"{stats.Runs:N0} runs    ·    {stats.Handoffs:N0} handoffs    ·    {b.Bypassed:N0} bypasses\n{b.Repeated:N0} repetitive lines    ·    {b.Omitted:N0} omitted lines"),
            ("Coverage","Includes automatic hook reductions, CLI runs and copied Playground results. Runs before version 1.2 are included in lifetime totals only.")]);
    }
}
