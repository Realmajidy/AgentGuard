using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using AgentGuard.Contracts.Protocol;

namespace AgentGuard.Infrastructure.Ipc;

internal static class PipeFrames
{
    public static async ValueTask<T> ReadAsync<T>(Stream stream, JsonTypeInfo<T> type, CancellationToken token)
    {
        var header = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > Limit<T>())
        {
            throw new InvalidDataException("Invalid IPC frame size.");
        }

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize(payload, type) ?? throw new JsonException("Missing request or response.");
    }

    public static async ValueTask WriteAsync<T>(
        Stream stream, T value, JsonTypeInfo<T> type, CancellationToken token)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(value, type);
        if (payload.Length > Limit<T>())
        {
            throw new InvalidDataException("IPC frame is too large.");
        }

        var frame = new byte[sizeof(int) + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame.AsSpan(sizeof(int)));
        await stream.WriteAsync(frame, token).ConfigureAwait(false);
    }

    private static int Limit<T>() => typeof(T) == typeof(DaemonResponse)
        ? DaemonProtocol.MaxResponseBytes : DaemonProtocol.MaxFrameBytes;
}
