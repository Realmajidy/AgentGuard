using AgentGuard.Integrations;
using Xunit;

namespace AgentGuard.Integration.Tests;

public sealed class DetectorTests
{
    [Theory]
    [InlineData(@"G:\Tools\antigravity\resources\bin\language_server.exe", "Antigravity")]
    [InlineData(@"G:\Tools\unrelated\language_server.exe", null)]
    [InlineData(@"G:\WindowsApps\OpenAI.Codex_26_x64\app\resources\codex.exe", "Codex")]
    [InlineData(@"G:\Tools\Codex\codex-editor.exe", null)]
    public void RequiresPathAndName(string path, string? expected)
    {
        Assert.Equal(expected, new AgentDetector().Adapters.SingleOrDefault(a => a.Matches(path))?.Name);
    }
}
