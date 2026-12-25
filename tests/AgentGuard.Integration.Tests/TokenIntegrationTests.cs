using System.Text;
using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Storage;
using AgentGuard.Infrastructure.Windows;
using AgentGuard.Integrations;
using Xunit;

namespace AgentGuard.Integration.Tests;

public sealed class TokenIntegrationTests : IDisposable
{
    private readonly string root = Directory.CreateDirectory(
        Path.Combine(AppContext.BaseDirectory, "token-tests", Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public async Task WrapperKeepsExitCodeAndSeparateStreams()
    {
        using var output = new MemoryStream();
        using var error = new MemoryStream();
        var result = await FilteredProcess.RunAsync(
            [Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile", "-NonInteractive",
                "-Command", """
                [Console]::WriteLine('PASS one')
                [Console]::WriteLine('PASS two')
                [Console]::Error.WriteLine('warning from stderr')
                exit 17
                """],
            new FilterOptions(5, 0), output, error, default);
        Assert.Equal(17, result.ExitCode);
        Assert.Equal(1, result.Stats.Repeated);
        Assert.Equal("PASS one", Encoding.UTF8.GetString(output.ToArray()).Trim());
        Assert.Equal("warning from stderr", Encoding.UTF8.GetString(error.ToArray()).Trim());
    }

    [Fact]
    public async Task ConcurrentCountersSurviveRestartAndCorruption()
    {
        var store = new EfficiencyStore(root);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => store.RecordAsync(new Reduction(100, 20, 2, 1, 0), default)));
        await store.RecordAsync(null, default);
        var stats = new EfficiencyStore(root).Load();
        Assert.Equal(8, stats.Runs);
        Assert.Equal(1, stats.Handoffs);
        Assert.Equal(640, stats.Bytes.Saved);
        var path = Path.Combine(root, "efficiency.json");
        await File.WriteAllTextAsync(path, "{");
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(() => store.RecordAsync(null, default));
        Assert.Equal("{", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public void SharedSkillsCanBeReinstalledAndRespectUserChanges()
    {
        var exe = Environment.ProcessPath!;
        var binary = Path.Combine(root, "AgentGuard.Daemon.exe");
        File.WriteAllText(binary, Path.GetFileName(exe));
        SkillInstaller.Apply(root, binary, "install");
        SkillInstaller.Apply(root, binary, "install");
        Assert.Equal("Current", SkillInstaller.Apply(root, binary, "validate"));
        SkillInstaller.Apply(root, binary, "uninstall");
        Assert.Equal("Missing", SkillInstaller.Apply(root, binary, "validate"));
        SkillInstaller.Apply(root, binary, "install");
        var skill = Path.Combine(root, ".agents", "skills", "handoff", "SKILL.md");
        File.AppendAllText(skill, "\nuser change");
        Assert.Throws<InvalidDataException>(() => SkillInstaller.Apply(root, binary, "uninstall"));
        Assert.EndsWith("user change", File.ReadAllText(skill));
    }

    public void Dispose() => Directory.Delete(root, true);
}
