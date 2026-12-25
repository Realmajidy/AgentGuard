using AgentGuard.Core.Models;
using AgentGuard.Core.Monitoring;
using Xunit;

namespace AgentGuard.Core.Tests;

public sealed class MonitoringTests
{
    private readonly ProcessIoMonitor monitor = new();

    private Activity Sample(int second, ulong mb, int generation = 1) =>
        monitor.Observe([new(new(7, generation), 2, "Codex", "codex", "codex.exe", 0, mb * 1000000)],
            TimeSpan.FromSeconds(second), DateTimeOffset.UnixEpoch.AddSeconds(second), GuardianSettings.Defaults);

    [Fact]
    public void ReusedPidAndResetHaveNoSpuriousDelta()
    {
        Assert.Null(Sample(0, 100).Processes.Single().Rate);
        Assert.Equal(120, Sample(3, 106).Processes.Single().Rate);
        Assert.Null(Sample(8, 999, 2).Processes.Single().Rate);
        Assert.Null(Sample(13, 1, 2).Processes.Single().Rate);
        Assert.Equal(6000000UL, Sample(18, 1, 2).SessionWrites);
    }

    [Fact]
    public void ConsecutiveSamplesRaiseOneAlertWithinCooldown()
    {
        Sample(0, 0);
        Assert.Empty(Sample(5, 10).Alerts);
        Assert.Equal(10, Sample(10, 20).Alerts.Single().Seconds);
        Assert.Equal(1, Sample(15, 30).AlertCount);
    }

    [Fact]
    public void SleepAndLowRateBreakSustainedWindow()
    {
        Sample(0, 0);
        Sample(5, 10);
        Sample(10, 10);
        Assert.Empty(Sample(15, 20).Alerts);
        Assert.Empty(Sample(70, 200).Alerts);
    }
}
