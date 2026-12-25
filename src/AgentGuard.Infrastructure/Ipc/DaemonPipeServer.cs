using System.IO.Pipes;
using System.Text.Json;
using AgentGuard.Contracts.Protocol;

namespace AgentGuard.Infrastructure.Ipc;

public sealed class DaemonPipeServer(string name, Func<DaemonStatus> getStatus)
{
    private static readonly TimeSpan ClientDeadline = TimeSpan.FromSeconds(4);
    private static readonly DaemonResponse Ok = new(DaemonProtocol.Version, DaemonProtocol.Ok);

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        using var pipe = LocalIpc.CreateServer(name);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await pipe.WaitForConnectionAsync(stoppingToken).ConfigureAwait(false);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                deadline.CancelAfter(ClientDeadline);
                try
                {
                    if (LocalIpc.IsClientInSession(pipe))
                    {
                        await HandleClientAsync(pipe, deadline.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException)
                {
                    // Closed, timed out, or invalid frame. Discard this client and listen again.
                }
                finally
                {
                    pipe.Disconnect();
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal host shutdown while waiting for a client.
        }
    }

    private async Task HandleClientAsync(Stream stream, CancellationToken token)
    {
        var negotiated = false;
        while (true)
        {
            DaemonRequest request;
            try
            {
                request = await PipeFrames.ReadAsync(stream, DaemonJsonContext.Default.DaemonRequest, token)
                    .ConfigureAwait(false);
            }
            catch (JsonException)
            {
                await WriteAsync(stream, Error("invalid-message"), token).ConfigureAwait(false);
                continue;
            }

            if (request.Version == DaemonProtocol.Version && negotiated && request.Operation == DaemonProtocol.Disconnect)
            {
                return;
            }

            var response = request.Version != DaemonProtocol.Version
                ? Error("unsupported-version")
                : request.Operation switch
                {
                    DaemonProtocol.Hello => Ok,
                    _ when !negotiated => Error("hello-required"),
                    DaemonProtocol.Ping => Ok,
                    DaemonProtocol.Status => new(DaemonProtocol.Version, DaemonProtocol.Status, getStatus()),
                    _ => Error("unknown-operation")
                };
            negotiated |= request.Version == DaemonProtocol.Version && request.Operation == DaemonProtocol.Hello;
            await WriteAsync(stream, response, token).ConfigureAwait(false);
        }
    }

    private static DaemonResponse Error(string error) => new(DaemonProtocol.Version, DaemonProtocol.Error, Error: error);

    private static ValueTask WriteAsync(Stream stream, DaemonResponse response, CancellationToken token) =>
        PipeFrames.WriteAsync(stream, response, DaemonJsonContext.Default.DaemonResponse, token);
}
