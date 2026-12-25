using AgentGuard.Core.Models;
using AgentGuard.Core.Monitoring;
using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Infrastructure.Storage;
using Xunit;

namespace AgentGuard.Infrastructure.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string directory = Directory.CreateDirectory(
        Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public async Task CorruptSettingsArePreservedAndPreviousSettingsAreLoaded()
    {
        var path = Path.Combine(directory, "settings.json");
        var store = new JsonSettingsStore(directory);
        Assert.Equal(SettingsState.Defaults, (await store.LoadAsync(default)).State);
        Assert.False(File.Exists(path));
        await store.SaveAsync(GuardianSettings.Defaults, default);
        await store.SaveAsync(GuardianSettings.Defaults with { StatusRefreshSeconds = 12 }, default);
        Assert.Equal(12, (await store.LoadAsync(default)).Settings.StatusRefreshSeconds);

        await File.WriteAllTextAsync(path, "{");
        var result = await store.LoadAsync(default);
        Assert.Equal(SettingsState.Recovered, result.State);
        Assert.Equal(GuardianSettings.Defaults, result.Settings);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(GuardianSettings.Defaults, default));
        Assert.Equal("{", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task CancellingASaveKeepsExistingSettings()
    {
        var store = new JsonSettingsStore(directory);
        await store.SaveAsync(GuardianSettings.Defaults, default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            store.SaveAsync(GuardianSettings.Defaults with { StatusRefreshSeconds = 10 }, new CancellationToken(true)));
        Assert.Equal(GuardianSettings.Defaults, (await store.LoadAsync(default)).Settings);
        Assert.False(File.Exists(Path.Combine(directory, "settings.json.bak")));
    }

    [Fact]
    public void LogRotatesAtTheSizeLimit()
    {
        var path = Path.Combine(directory, "agentguard.log");
        using (var stream = File.Create(path))
        {
            stream.SetLength(RollingLog.MaxBytes);
        }

        new RollingLog(directory, TimeProvider.System).Write(LifecycleEvent.Started);
        Assert.Equal(RollingLog.MaxBytes, new FileInfo(path + ".1").Length);
        Assert.EndsWith(" Started" + Environment.NewLine, File.ReadAllText(path));
    }

    [Fact]
    public async Task UnknownSettingsAndLedgerFieldsAreIgnored()
    {
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "settings.json"),
            """{"schemaVersion":1,"sampleSeconds":7,"futureSetting":{"x":1}}""");
        var loaded = await new JsonSettingsStore(directory).LoadAsync(default);
        Assert.Equal(SettingsState.Loaded, loaded.State);
        Assert.Equal(7, loaded.Settings.SampleSeconds);

        var store = new EfficiencyStore(directory);
        await store.RecordAsync(new Reduction(100, 20, 2, 1, 0), default, "codex");
        await store.RecordAsync(new Reduction(80, 10, 1, 0, 0), default, "codex");
        Assert.True(File.Exists(Path.Combine(directory, "efficiency.json.bak")));
        var path = Path.Combine(directory, "efficiency.json");
        var node = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        node["futureField"] = true;
        await File.WriteAllTextAsync(path, node.ToJsonString());
        var totals = new EfficiencyStore(directory).Load();
        Assert.Equal(2, totals.Runs);
        Assert.Equal(2, totals.Codex!.Runs);
        await store.RecordAsync(null, default);
        Assert.Equal(1, new EfficiencyStore(directory).Load().Handoffs);

        node = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        node["Codex"]!["Output"] = 999;
        await File.WriteAllTextAsync(path, node.ToJsonString());
        Assert.Throws<InvalidDataException>(() => new EfficiencyStore(directory).Load());
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
