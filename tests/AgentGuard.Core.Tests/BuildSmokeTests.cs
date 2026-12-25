using System.Runtime.InteropServices;
using AgentGuard.Core.Models;
using Xunit;

namespace AgentGuard.Core.Tests;

public sealed class BuildSmokeTests
{
    [Fact]
    public void CoreAssemblyLoadsInAnX64TestHost()
    {
        Assert.Equal(Architecture.X64, RuntimeInformation.ProcessArchitecture);
        Assert.True(GuardianSettings.Defaults.IsValid);
    }
}
