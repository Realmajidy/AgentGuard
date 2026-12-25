using AgentGuard.Core.Models;
using Xunit;

namespace AgentGuard.Core.Tests;

public sealed class GuardianSettingsTests
{
    [Theory]
    [InlineData(1, 2, true)]
    [InlineData(1, 60, true)]
    [InlineData(1, 1, false)]
    [InlineData(1, 61, false)]
    [InlineData(2, 5, false)]
    public void ValidatesSchemaAndRefreshInterval(int schema, int seconds, bool valid)
    {
        var settings = new GuardianSettings { SchemaVersion = schema, StatusRefreshSeconds = seconds };
        Assert.Equal(valid, settings.IsValid);
    }
}
