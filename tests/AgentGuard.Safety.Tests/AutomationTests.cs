using AgentGuard.Core.Models;
using AgentGuard.Core.Monitoring;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Storage;
using Xunit;

namespace AgentGuard.Safety.Tests;

public sealed class AutomationTests
{
    [Fact]
    public void RestartCancelsDebounceAndDoesNotOverlap()
    {
        var flow = new AgentLifecycle(TimeSpan.FromSeconds(5));
        bool Step(int seconds, bool active = false, bool busy = false) =>
            flow.Tick(TimeSpan.FromSeconds(seconds), active, true, busy);
        Assert.False(Step(0));
        Assert.False(Step(1, true));
        Assert.False(Step(2));
        Assert.False(Step(6, true));
        Assert.False(Step(7));
        Assert.False(Step(11));
        Assert.True(Step(12));
        Assert.False(Step(13, true, true));
        Assert.False(Step(14, false, true));
        Assert.False(Step(19, false, true));
        Assert.True(Step(20));
        Assert.False(Step(21));
        Assert.Equal(AgentState.Idle, flow.State);
    }

    [Fact]
    public void SustainedRunWithUncertainSamplesDiscardsUnsafeExit()
    {
        var flow = new AgentLifecycle(TimeSpan.FromSeconds(5));
        int runs = 0;
        for (int i = 0; i < 86400; i++)
        {
            if (flow.Tick(TimeSpan.FromSeconds(i), i % 30 == 0, i % 60 != 3, false, i % 60 == 12)) runs++;
        }
        Assert.Equal(1440, runs);
    }

    [Theory]
    [InlineData(@"\\server\share\project")]
    [InlineData(@"project\relative")]
    [InlineData(@"G:\")]
    [InlineData(@"G:\project\..\other")]
    [InlineData(@"G:\dir:file")]
    public void RejectsUnsafeRoot(string root)
    {
        Assert.False(new GuardianSettings(1, ProjectRoots: [root]).IsValid);
    }

    [Fact]
    public void AcceptsAnyLocalDriveButNotNetworkPaths()
    {
        Assert.True(new GuardianSettings(1, ProjectRoots: [@"C:\project", @"D:\data\work"]).IsValid);
        Assert.False(new GuardianSettings(1, ProjectRoots: [@"\\server\share\project"]).IsValid);
        Assert.False(new GuardianSettings(1, ProjectRoots: [@"C:" ]).IsValid);
        Assert.False(new GuardianSettings(1, ProjectRoots: [@"C:\bad""name"]).IsValid);
    }

    [Fact]
    public async Task LegacySettingsAndMultipleReadOnlyRoots()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"));
        var a = Directory.CreateDirectory(Path.Combine(root, "first")).FullName;
        var b = Directory.CreateDirectory(Path.Combine(root, "second")).FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "settings.json"), """{"schemaVersion":1,"sampleSeconds":3}""");
            var loaded = await new JsonSettingsStore(root).LoadAsync(default);
            Assert.Equal(SettingsState.Loaded, loaded.State);
            Assert.Equal(5, loaded.Settings.ExitDebounceSeconds);
            Assert.Equal(3, loaded.Settings.SampleSeconds);
            Directory.CreateDirectory(Path.Combine(a, ".git"));
            Directory.CreateDirectory(Path.Combine(a, "node_modules", "nested", ".git"));
            var marker = Path.Combine(b, "package.json");
            File.WriteAllText(marker, "{}");
            using var watcher = new ProjectWatcher([a,b]);
            watcher.Poll(TimeSpan.Zero, default);
            Assert.Equal(new[] {a,b}, watcher.Current.Paths);
            Assert.False(watcher.Current.Partial);
            Assert.Equal("{}", File.ReadAllText(marker));
            File.Delete(marker);
            watcher.Poll(TimeSpan.FromHours(1), default);
            Assert.Equal(a, Assert.Single(watcher.Current.Paths));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void NvmeLogChecksSizeOffsetAndOverflow()
    {
        byte[] response = new byte[560];
        Buffer.BlockCopy(new int[] {48,48,3,2,2,0,40,512}, 0, response, 0, 32);
        Assert.Null(NvmeHealth.Parse(response));
        var log = response.AsSpan(48);
        log[1] = 47;
        log[2] = 1;
        log[5] = 101;
        log[48] = 2;
        log[128] = 8;
        log[160] = 4;
        Assert.Equal(new NvmeHealth(30,101,8,1024000,4,0), NvmeHealth.Parse(response));
        log[63] = 1;
        Assert.Null(NvmeHealth.Parse(response)!.WrittenBytes);
        Assert.Null(NvmeHealth.Parse(response.AsSpan(0,559)));
        response[24] = 41;
        Assert.Null(NvmeHealth.Parse(response));
    }
}
