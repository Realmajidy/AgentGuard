using System.IO.Pipes;
using System.Security.Principal;
using AgentGuard.Contracts.Protocol;

namespace AgentGuard.Infrastructure.Ipc;

public sealed class DaemonPipeClient(string name)
{
    public async Task<DaemonStatus> FetchStatusAsync(CancellationToken stoppingToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        var token = deadline.Token;
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(token).ConfigureAwait(false);
        if (!LocalIpc.IsServerInSession(pipe))
        {
            throw new UnauthorizedAccessException("The named pipe server is outside the current Windows session.");
        }

        await ExchangeAsync(pipe, DaemonProtocol.Hello, DaemonProtocol.Ok, token).ConfigureAwait(false);
        var response = await ExchangeAsync(pipe, DaemonProtocol.Status, DaemonProtocol.Status, token).ConfigureAwait(false);
        var status = response.Status;
        if (status is null || status.ProcessId <= 0 || !Version.TryParse(status.ApplicationVersion, out _) ||
            status.StatusRefreshSeconds is < 2 or > 60 || status.StartedUtc == default ||
            status.ConfigurationState is not ("Loaded" or "Defaults" or "Recovered" or "Unavailable") ||
            status.Storage?.Drives.Any(d => d is null) == true ||
            status.Monitoring is { } data && (data.Sampled == default || data.TotalProcesses < data.Processes.Length ||
                data.Processes.Length > 32 || data.Alerts.Length > 8 || data.MbPerMinute < 0 ||
                data.Agents.Any(a => a is null) || data.Processes.Any(p => p is null || p.Pid <= 0) ||
                data.Alerts.Any(a => a is null || a.Duration < 0)))
        {
            throw new InvalidDataException("Invalid daemon status.");
        }

        await SendAsync(pipe, DaemonProtocol.Disconnect, token).ConfigureAwait(false);
        return status;
    }

    private static async Task<DaemonResponse> ExchangeAsync(
        PipeStream pipe, string operation, string kind, CancellationToken token)
    {
        await SendAsync(pipe, operation, token).ConfigureAwait(false);
        var response = await PipeFrames.ReadAsync(pipe, DaemonJsonContext.Default.DaemonResponse, token)
            .ConfigureAwait(false);
        if (response.Version != DaemonProtocol.Version || response.Error == "unsupported-version")
        {
            throw new NotSupportedException("The daemon protocol version is incompatible.");
        }
        if (response.Kind != kind || response.Error is not null)
        {
            throw new InvalidDataException("Unexpected daemon response.");
        }

        return response;
    }

    private static ValueTask SendAsync(Stream pipe, string operation, CancellationToken token) =>
        PipeFrames.WriteAsync(pipe, new DaemonRequest(DaemonProtocol.Version, operation),
            DaemonJsonContext.Default.DaemonRequest, token);
}
