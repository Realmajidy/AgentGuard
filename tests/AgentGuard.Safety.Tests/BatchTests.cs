using AgentGuard.Contracts.Protocol;
using AgentGuard.Core.Models;
using AgentGuard.Daemon.Monitoring;
using Xunit;

namespace AgentGuard.Safety.Tests;

public sealed class BatchTests : IDisposable
{
    private readonly string root = Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"));
    private readonly MonitoringSnapshot idle = new(DateTimeOffset.UtcNow, [], [], 0, 0, null, 0, 0, [], 0, null);

    [Fact]
    public async Task RepairOnlyApprovedMissingFilesWhileIdle()
    {
        var folder=Directory.CreateDirectory(Path.Combine(root,"project")).FullName;
        var path=Path.Combine(folder,".codex","hooks.json");
        await using var engine=new Automation(root,new GuardianSettings(1,HookProjects:[folder]),true,()=>false);
        engine.Observe(idle with {TotalProcesses=1},TimeSpan.Zero,default);
        Assert.False(File.Exists(path));
        engine.Observe(idle,TimeSpan.FromSeconds(1),default);
        engine.Observe(idle,TimeSpan.FromSeconds(6),default);
        await Task.Delay(100);
        engine.Observe(idle,TimeSpan.FromSeconds(12),default);
        Assert.True(File.Exists(path));
        File.WriteAllText(path,"custom");
        engine.Observe(idle,TimeSpan.FromMinutes(6),default);
        Assert.Equal("custom",File.ReadAllText(path));
    }

    private string Fixture()
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "logs")).FullName, "old.log");
        File.WriteAllText(path, "fixture");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-10));
        return path;
    }

    private void Exit(Automation engine)
    {
        engine.Observe(idle with { TotalProcesses = 1 }, TimeSpan.Zero, default);
        engine.Observe(idle, TimeSpan.FromSeconds(1), default);
        engine.Observe(idle, TimeSpan.FromSeconds(6), default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RechecksActivityBeforeQuarantiningOnlyApprovedFile(bool returned)
    {
        var log = Fixture();
        var other = Path.Combine(root, "logs", "other.log");
        File.Copy(log, other);
        var config = new GuardianSettings(1, AutoQuarantineLogs: [log]);
        await using var engine = new Automation(root, config, true, () => returned);
        Exit(engine);
        for (int i = 0; i < 150 && engine.Status?.State == "Optimizing"; i++)
        {
            await Task.Delay(20);
            engine.Observe(idle, TimeSpan.FromSeconds(7 + i), default);
        }
        Assert.Equal("Idle", engine.Status!.State);
        Assert.Single(engine.Status.Results);
        Assert.True(File.Exists(other));
        Assert.Equal(returned, File.Exists(log));
        Assert.False(File.Exists(Path.Combine(root, "operations", "auto-pending.json")));
        if (!returned)
        {
            var saved = Assert.Single(Directory.GetFiles(Path.Combine(root, "operations"), "log.data", SearchOption.AllDirectories));
            Assert.Equal("fixture", File.ReadAllText(saved));
        }
    }

    [Fact]
    public async Task PendingMarkerBlocksReplay()
    {
        var log = Fixture();
        var pending = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "operations")).FullName, "auto-pending.json");
        File.WriteAllText(pending, "{}");
        await using var engine = new Automation(root, new GuardianSettings(1, AutoQuarantineLogs: [log]), true, () => false);
        Exit(engine);
        Assert.Equal("Suspended", engine.Status!.State);
        Assert.Equal("PendingReview", engine.Status.Issue);
        Assert.True(File.Exists(log));
        Assert.True(File.Exists(pending));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }
}
