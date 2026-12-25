using AgentGuard.Contracts.Protocol;
using AgentGuard.Infrastructure.Ipc;
using AgentGuard.Infrastructure.Windows;
using Xunit;

namespace AgentGuard.Integration.Tests;

public sealed class PipeConnectionTests
{
    [Fact]
    public async Task ClientReadsStatusAfterServerRestarts()
    {
        var name = LocalIpc.PipeName + "." + Guid.NewGuid().ToString("N");
        var client = new DaemonPipeClient(name);
        var first = new DaemonStatus(123, "1.0.0", DateTimeOffset.UtcNow, 5, "Defaults");
        var second = first with { ProcessId = 124 };

        await VerifyConnectionAsync(first);
        await VerifyConnectionAsync(second);

        async Task VerifyConnectionAsync(DaemonStatus expected)
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var running = new DaemonPipeServer(name, () => expected).RunAsync(stop.Token);
            try
            {
                if (running.IsFaulted)
                {
                    await running;
                }
                Assert.Equal(expected, await client.FetchStatusAsync(stop.Token));
            }
            finally
            {
                await stop.CancelAsync();
                await running;
            }
        }
    }

    [Fact]
    public void SeparateLeasesPreventDuplicatesAndAllowRestart()
    {
        var name = "AgentGuard.Test." + Guid.NewGuid().ToString("N");
        using (var first = InstanceLease.TryAcquire(name))
        {
            Assert.NotNull(first);
            Assert.Null(InstanceLease.TryAcquire(name));
            using var otherApplication = InstanceLease.TryAcquire(name + ".UI");
            Assert.NotNull(otherApplication);
        }

        using var restarted = InstanceLease.TryAcquire(name);
        Assert.NotNull(restarted);
    }
}
