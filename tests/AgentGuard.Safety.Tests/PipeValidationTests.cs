using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using AgentGuard.Contracts.Protocol;
using AgentGuard.Infrastructure.Ipc;
using Xunit;

namespace AgentGuard.Safety.Tests;

public sealed class PipeValidationTests
{
    [Fact]
    public async Task InvalidCommandsAreRejectedAndServerAcceptsAnotherClient()
    {
        var name = LocalIpc.PipeName + "." + Guid.NewGuid().ToString("N");
        var status = new DaemonStatus(123, "1.0.0", DateTimeOffset.UtcNow, 5, "Defaults");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = stop.Token;
        var running = new DaemonPipeServer(name, () => status).RunAsync(token);
        try
        {
            if (running.IsFaulted)
            {
                await running;
            }
            using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                await pipe.ConnectAsync(token);
                Assert.Equal("unsupported-version", (await SendAsync(pipe, """{"version":99,"operation":"hello"}""", token)).Error);
                Assert.Equal("hello-required", (await SendAsync(pipe, """{"version":5,"operation":"status"}""", token)).Error);
                Assert.Equal("ok", (await SendAsync(pipe, """{"version":5,"operation":"hello"}""", token)).Kind);
                Assert.Equal("ok", (await SendAsync(pipe, """{"version":5,"operation":"ping"}""", token)).Kind);
                Assert.Equal("unknown-operation", (await SendAsync(pipe, """{"version":5,"operation":"other"}""", token)).Error);
                Assert.Equal("invalid-message", (await SendAsync(pipe, """{"version":5,"operation":"status","extra":true}""", token)).Error);

                var invalidFrame = new byte[sizeof(int)];
                BinaryPrimitives.WriteInt32LittleEndian(invalidFrame, DaemonProtocol.MaxFrameBytes + 1);
                await pipe.WriteAsync(invalidFrame, token);
                Assert.Equal(0, await pipe.ReadAsync(new byte[1], token));
            }

            Assert.Equal(status, await new DaemonPipeClient(name).FetchStatusAsync(token));
        }
        finally
        {
            await stop.CancelAsync();
            await running;
        }
    }

    private static async Task<DaemonResponse> SendAsync(Stream pipe, string json, CancellationToken token)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await pipe.WriteAsync(header, token);
        await pipe.WriteAsync(payload, token);
        await pipe.ReadExactlyAsync(header, token);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        Assert.InRange(length, 1, DaemonProtocol.MaxFrameBytes);
        var response = new byte[length];
        await pipe.ReadExactlyAsync(response, token);
        return JsonSerializer.Deserialize(response, DaemonJsonContext.Default.DaemonResponse)!;
    }
}
