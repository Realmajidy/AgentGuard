using AgentGuard.Daemon.Hosting;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Storage;
using AgentGuard.Core.Models;
using System.Text;
using System.Text.Json;
using Xunit;

namespace AgentGuard.Safety.Tests;

public sealed class OutputHookTests : IDisposable
{
    private readonly string root = Path.Combine(AppContext.BaseDirectory, "hook-" + Guid.NewGuid().ToString("N"));
    private static readonly string Log=string.Concat(Enumerable.Repeat("info Restoring cached packages\n",360))+
            "warning AG123 keep this\nBuild succeeded\n";
    private Task<string> Run(string client, object payload) => OutputHook.Handle(
        new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(payload)),client,root,CancellationToken.None);
    private static object Google(string text,string error="",string tool="run_command") =>
        new {hookEventName="PostToolUse", toolCall=new { name=tool },result=text,error,lastUserInput="private prompt"};
    private static object Codex(object output) => new {hook_event_name="PostToolUse",tool_name="Bash",tool_response=output};

    [Fact]
    public async Task ReplacesGoogleAndCodexLogsAndOnlyStoresCounters()
    {
        var result=await Run("antigravity",Google("Command exited with code 0.\n\n Command output:\n"+Log));
        Assert.Contains("overwriteResult",result);
        Assert.Contains("AG123",result);
        Assert.True(result.Length<Log.Length/5);
        var codex=await Run("codex",Codex(new {exit_code=0,output=Log}));
        Assert.Contains("stopReason",codex);
        Assert.Contains("AG123",codex);
        Assert.True(codex.Length<Log.Length/5);
        var totals=new EfficiencyStore(root).Load();
        Assert.Equal(1,totals.Codex!.Runs);
        Assert.Equal(1,totals.Antigravity!.Runs);
        var ledger=File.ReadAllText(Path.Combine(root,"efficiency.json"));
        Assert.DoesNotContain("Restoring",ledger);
        Assert.DoesNotContain("private prompt",ledger);
    }

    [Fact]
    public async Task NumberedLogsPreserveDiagnosticsAndLineNumbers()
    {
        var text=string.Join("\n",Enumerable.Range(1,280).Select(i=>$"{i}: info Restoring"))+
            "\n281: warning AG123\n282: Build succeeded";
        object Event(string path)=>new { hookEventName="PostToolUse", toolCall=new { name="read_file",args=new { Path=path } }, result=text };
        Assert.Equal("{}",await Run("antigravity",Event("main.cs")));
        var output=await Run("antigravity",Event("build.log"));
        Assert.Equal(output,await Run("antigravity",Event("\"build.log\"")));
        Assert.Contains("281: warning AG123",output);
        Assert.Contains("280: info Restoring",output);
        Assert.DoesNotContain("113: info Restoring",output);
    }

    [Theory]
    [InlineData("Get-Content build.log",true)]
    [InlineData("Get-Content .\\logs\\test.log",true)]
    [InlineData("Get-Content build.log; echo ok",false)]
    [InlineData("cat *.log",false)]
    [InlineData("Get-Content source.cs",false)]
    [InlineData("Get-Content $env:HOME.log",false)]
    [InlineData("Get-Content test.log | Measure-Object",false)]
    public async Task PreFilterIsLimitedToLiteralReads(string command,bool rewrite)
    {
        var response = await Run("codex", new { hook_event_name = "PreToolUse", tool_name = "Bash", tool_input = new { command } });
        Assert.Equal(rewrite, response.Contains("filter-log"));
        if (!rewrite) Assert.Equal("{}", response);
        else
        {
            Assert.Contains("updatedInput", response);
            Assert.DoesNotContain("permissionDecision", response);
            Assert.DoesNotContain("\"allow\"", response);
        }
    }

    [Fact]
    public async Task MalformedPayloadsFailOpenWithoutThrowing()
    {
        Assert.Equal("{}", await Run("codex", new { hook_event_name = "PreToolUse", tool_name = "Bash" }));
        Assert.Equal("{}", await Run("codex", new { hook_event_name = "PreToolUse", tool_name = "Bash", tool_input = new { command = 5 } }));
        Assert.Equal("{}", await Run("codex", new { hook_event_name = "PostToolUse", tool_name = "Bash", tool_response = new { exit_code = "0", output = Log } }));
        Assert.Equal("{}", await Run("codex", new { hook_event_name = "PostToolUse", tool_name = "Bash", tool_response = new { metadata = new { exit_code = "zero" }, output = Log } }));
        Assert.Equal("{}", await Run("codex", new { hook_event_name = "PostToolUse", tool_name = "Bash" }));
        Assert.Equal("{}", await Run("antigravity", new { hookEventName = "PostToolUse", result = Log }));
        Assert.Equal("{}", await Run("antigravity", new { hookEventName = "PostToolUse", toolCall = new { name = "read_file" }, result = Log }));
        Assert.Equal("{}", await Run("antigravity", new { hookEventName = "PostToolUse", toolCall = 3, result = Log }));
        Assert.Equal("{}", await Run("antigravity", new { hookEventName = "PostToolUse", toolCall = new { name = "run_command" }, error = "", result = new { text = "x" } }));
    }

    [Fact]
    public async Task PipeReportsEmptyInputPassesSmallInputAndCondensesLogs()
    {
        using var emptyOutput = new MemoryStream();
        Assert.Equal(1, await OutputHook.Pipe(new MemoryStream(), emptyOutput, root));
        Assert.Equal(0, emptyOutput.Length);

        var small = Encoding.UTF8.GetBytes("small log");
        using var smallOutput = new MemoryStream();
        Assert.Equal(0, await OutputHook.Pipe(new MemoryStream(small), smallOutput, root));
        Assert.Equal(small, smallOutput.ToArray());

        var log = string.Concat(Enumerable.Repeat("info Restoring cached packages\n", 200)) + "warning AG123\n";
        using var logOutput = new MemoryStream();
        Assert.Equal(0, await OutputHook.Pipe(new MemoryStream(Encoding.UTF8.GetBytes(log)), logOutput, root));
        var text = Encoding.UTF8.GetString(logOutput.ToArray());
        Assert.Contains("AG123", text);
        Assert.True(text.Length < log.Length / 4);
    }

    [Fact]
    public void ExistingHookEntriesArePreservedAcrossEnableAndDisable()
    {
        Directory.CreateDirectory(root);
        var codexPath = Path.Combine(root, ".codex", "hooks.json");
        var googlePath = Path.Combine(root, ".agents", "hooks.json");
        Directory.CreateDirectory(Path.GetDirectoryName(codexPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(googlePath)!);
        File.WriteAllText(codexPath, """{"hooks":{"PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"echo other","timeout":4}]}]},"other":true}""");
        File.WriteAllText(googlePath, """{"OtherTool":{"PostToolUse":[]}}""");
        var manager = new WorkspaceHooks(root, typeof(OutputHook).Assembly.Location);
        Assert.Contains("Configured", manager.Manage(root, "enable"));
        using (var doc = JsonDocument.Parse(File.ReadAllText(codexPath)))
        {
            Assert.True(doc.RootElement.GetProperty("other").GetBoolean());
            var pre = doc.RootElement.GetProperty("hooks").GetProperty("PreToolUse");
            Assert.Equal(2, pre.GetArrayLength());
            Assert.Contains("echo other", pre[0].GetRawText());
            Assert.Contains("hook codex", pre[1].GetRawText());
            Assert.Equal(1, doc.RootElement.GetProperty("hooks").GetProperty("PostToolUse").GetArrayLength());
        }
        using (var doc = JsonDocument.Parse(File.ReadAllText(googlePath)))
        {
            Assert.True(doc.RootElement.TryGetProperty("OtherTool", out _));
            Assert.Contains("hook antigravity", doc.RootElement.GetProperty("AgentGuard").GetRawText());
        }
        Assert.Contains("Configured", manager.Manage(root, "status"));
        Assert.Contains("Removed", manager.Manage(root, "disable"));
        using (var doc = JsonDocument.Parse(File.ReadAllText(codexPath)))
        {
            Assert.True(doc.RootElement.GetProperty("other").GetBoolean());
            Assert.Equal(1, doc.RootElement.GetProperty("hooks").GetProperty("PreToolUse").GetArrayLength());
            Assert.False(doc.RootElement.GetProperty("hooks").TryGetProperty("PostToolUse", out _));
        }
        using (var doc = JsonDocument.Parse(File.ReadAllText(googlePath)))
        {
            Assert.True(doc.RootElement.TryGetProperty("OtherTool", out _));
            Assert.False(doc.RootElement.TryGetProperty("AgentGuard", out _));
        }

        var userHome = Path.Combine(root, "home");
        Directory.CreateDirectory(Path.Combine(userHome, ".codex"));
        Directory.CreateDirectory(Path.Combine(userHome, ".gemini", "config"));
        Assert.Contains("Configured", manager.ManageUser(userHome, "enable"));
        Assert.True(File.Exists(Path.Combine(userHome, ".codex", "hooks.json")));
        Assert.True(File.Exists(Path.Combine(userHome, ".gemini", "config", "hooks.json")));
        Assert.Contains("Removed", manager.ManageUser(userHome, "disable"));
        Assert.False(File.Exists(Path.Combine(userHome, ".codex", "hooks.json")));
        Assert.False(File.Exists(Path.Combine(userHome, ".gemini", "config", "hooks.json")));
    }

    [Fact]
    public async Task BypassesUnsafeCases()
    {
        Assert.Equal("{}",await Run("antigravity",Google(Log,"failed")));
        Assert.Equal("{}",await Run("antigravity",Google(Log,"","read_file")));
        Assert.Equal("{}",await Run("antigravity",Google("{\n"+Log+"}")));
        Assert.Equal("{}",await Run("codex",Codex(new {exit_code=1,output=Log})));
        Assert.Equal("{}",await Run("codex",Codex(new {metadata=new {exit_code=1},output=Log})));
        Assert.Equal("{}",await Run("codex",Codex(new {session_id=2,output=Log})));
        Assert.Equal("{}",await Run("codex",Codex("info ok")));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task PauseAndPrivacyAreRespected()
    {
        var settings=new JsonSettingsStore(root);
        await settings.SaveAsync(GuardianSettings.Defaults with {PauseOptimization=true},default);
        Assert.Equal("{}",await Run("antigravity",Google(Log)));
        await settings.SaveAsync(GuardianSettings.Defaults with {RecordEfficiency=false},default);
        Assert.Contains("AG123",await Run("antigravity",Google(Log)));
        Assert.Equal(0,new EfficiencyStore(root).Load().Runs);
    }

    [Fact]
    public void ReversibleAndPreservesCustomHooks()
    {
        Directory.CreateDirectory(root);
        var manager=new WorkspaceHooks(root,typeof(OutputHook).Assembly.Location);
        manager.Manage(root,"enable");
        var path=Path.Combine(root,".agents","hooks.json");
        using var configuration=JsonDocument.Parse(File.ReadAllBytes(path));
        var group=configuration.RootElement.GetProperty("AgentGuard").GetProperty("PostToolUse")[0];
        Assert.Contains("read_file",group.GetProperty("matcher").GetString());
        Assert.Contains("hook antigravity",group.GetProperty("hooks")[0].GetProperty("command").GetString());
        File.WriteAllText(path,"custom");
        Assert.Contains("preserved",manager.Manage(root,"enable"));
        manager.Manage(root,"disable");
        Assert.Equal("custom",File.ReadAllText(path));
        Assert.False(File.Exists(Path.Combine(root,".codex","hooks.json")));
        Assert.Throws<InvalidDataException>(()=>manager.Manage(@"\\server\share\example","enable"));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(MaintenanceScope.CheckPath(root),true);
    }
}
