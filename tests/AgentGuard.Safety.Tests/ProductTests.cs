using AgentGuard.Core.Models;
using AgentGuard.Core.Monitoring;
using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Storage;
using Xunit;

namespace AgentGuard.Safety.Tests;

public sealed class ProductTests : IDisposable
{
    private readonly string root = Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task PlaygroundRetainsDiagnosticsWithoutRecording()
    {
        var input=string.Join("\r",Enumerable.Repeat("\u001b[33minfo Loading dependencies\u001b[0m",120))+
            "\rerror CS001: Bad configuration\rBuild failed";
        var value=await Optimizer.PreviewAsync(input,Optimizer.Options("Balanced",0,0),default);
        Assert.True(value.Bytes.Saved>0);
        Assert.Contains("CS001",value.Text);
        Assert.DoesNotContain("\u001b",value.Text,StringComparison.Ordinal);
        Assert.Equal(2,value.Diagnostics.Length);
    }

    [Theory]
    [InlineData("Conservative")]
    [InlineData("Balanced")]
    [InlineData("Aggressive")]
    [InlineData("Custom")]
    public async Task CodeProtected(string profile)
    {
        const string input="class Foo {\n   int x;\n}";
        var value=await Optimizer.PreviewAsync(input,Optimizer.Options(profile,30,4),default);
        Assert.Equal(input,value.Text);
        Assert.Equal(0,value.Bytes.Saved);
    }

    [Fact]
    public void PolicyLimits()
    {
        Assert.Throws<ArgumentException>(()=>Optimizer.Options("Custom",10,11));
        Assert.False(new GuardianSettings(1,PricePerMillion:-1).IsValid);
        Assert.False(new GuardianSettings(1,Profile:"Invalid").IsValid);
        Assert.True(new GuardianSettings(1,Profile:"Balanced",PricePerMillion:0.5m).IsValid);
    }

    [Fact]
    public void RecommendationsAreBoundedAndDisjoint()
    {
        var output=Directory.CreateDirectory(Path.Combine(root,"dist")).FullName;
        File.WriteAllText(Path.Combine(root,"a.cs"),"Test");
        File.WriteAllText(Path.Combine(root,"b.cs"),"Test");
        File.WriteAllText(Path.Combine(output,"bundle.min.js"),"Generated");
        File.WriteAllText(Path.Combine(root,"credentials.json"),"Test");
        var first=ContextScan.Analyze(root,false,default);
        Assert.Equal(9,first.Avoidable);
        Assert.Equal(17,first.TextBytes);
        Assert.Equal(0,first.HashedBytes);
        Assert.Equal(1,first.Sensitive);
        var second=ContextScan.Analyze(root,true,default);
        Assert.Equal(13,second.Avoidable);
        Assert.Equal(8,second.HashedBytes);
        Assert.Equal(4,second.Files);
        Assert.Equal("Test",File.ReadAllText(Path.Combine(root,"a.cs")));
        Assert.Throws<InvalidDataException>(()=>ContextScan.Analyze(@"G:\",false,default));
        Assert.Throws<OperationCanceledException>(()=>ContextScan.Analyze(root,false,new CancellationToken(true)));
    }

    [Fact]
    public async Task UpgradesLedgerWithoutInventingDates()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root,"efficiency.json"),
            """{"Version":1,"Runs":5,"Handoffs":0,"Bytes":{"InputBytes":500,"OutputBytes":100,"Repeated":2,"Omitted":1,"Bypassed":0}}""");
        var store=new EfficiencyStore(root);
        Assert.Null(store.Load().Days);
        await store.RecordAsync(new Reduction(120,20,0,0,0),default);
        await store.RecordAsync(new Reduction(90,10,0,0,0),default);
        var totals=store.Load();
        Assert.Equal(7,totals.Runs);
        var day=Assert.Single(totals.Days!);
        Assert.Equal(2,day.Runs);
        Assert.Equal(210,day.Input);
        Assert.Equal(30,day.Output);
    }

    [Fact]
    public void CpuRequiresTwoSamplesOfSameProcess()
    {
        var monitor=new ProcessIoMonitor();
        var sample=new ProcessSample(new(7,2),1,"Codex","codex","",0,0,0,1024);
        var first=monitor.Observe([sample],TimeSpan.Zero,DateTimeOffset.UtcNow,GuardianSettings.Defaults);
        Assert.Null(Assert.Single(first.Processes).CpuPercent);
        var next=monitor.Observe([sample with { CpuTicks=TimeSpan.TicksPerSecond }],TimeSpan.FromSeconds(2),DateTimeOffset.UtcNow,GuardianSettings.Defaults);
        Assert.Equal(50d/Environment.ProcessorCount,Assert.Single(next.Processes).CpuPercent);
    }

    [Fact]
    public void ProjectPolicyAndSensitiveHeuristicAreApplied()
    {
        Directory.CreateDirectory(Path.Combine(root, "dist"));
        Directory.CreateDirectory(Path.Combine(root, "cache"));
        File.WriteAllText(Path.Combine(root, "tokenizer.cs"), "class Tokenizer {}");
        File.WriteAllText(Path.Combine(root, "dist", "app.js"), "console.log(1)");
        File.WriteAllText(Path.Combine(root, "cache", "temp.cs"), "class Temp {}");
        File.WriteAllText(Path.Combine(root, ".agentguard.json"), """{"include":["dist/app.js"],"skipDirectories":["cache"],"futureKey":true}""");
        var report = ContextScan.Analyze(root, false, default);
        Assert.Equal(0, report.Sensitive);
        Assert.Contains(report.Suggestions, s => s.Path == Path.Combine("dist", "app.js") && s.Reason.StartsWith("Include"));
        Assert.Contains(report.Suggestions, s => s.Path == Path.Combine("cache", "temp.cs") && s.Reason.StartsWith("Skip"));
        Assert.DoesNotContain(report.Suggestions, s => s.Path == "tokenizer.cs");
    }

    [Fact]
    public void EffectiveFilterOptionsAreSharedByAllEntryPoints()
    {
        var defaults = Optimizer.FromSettings(GuardianSettings.Defaults);
        Assert.Equal(new FilterOptions(200, 30, false), defaults);
        var custom = Optimizer.FromSettings(GuardianSettings.Defaults with { Profile = "Custom", TokenLines = 40 });
        Assert.Equal(new FilterOptions(40, 20, true), custom);
        var explicitTail = Optimizer.FromSettings(GuardianSettings.Defaults with { Profile = "Custom", TokenLines = 40, TokenTail = 15 });
        Assert.Equal(new FilterOptions(40, 15, true), explicitTail);
        var hooks = custom with { Log = false };
        Assert.False(hooks.Log);
        var conservative = Optimizer.FromSettings(GuardianSettings.Defaults with { Profile = "Conservative" });
        Assert.Equal(new FilterOptions(500, 60), conservative);
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root,true);
    }
}
