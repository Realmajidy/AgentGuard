using System.Text.Json;
using System.Text.Json.Serialization;
using AgentGuard.Core.Models;

namespace AgentGuard.Infrastructure.Storage;

public enum SettingsState { Loaded, Defaults, Recovered, Unavailable }

public sealed record SettingsRead(GuardianSettings Settings, SettingsState State);

public sealed class JsonSettingsStore(string directory)
{
    private const int MaxSettingsBytes = 16 * 1024;
    private readonly string path = Path.Combine(directory, "settings.json");
    private readonly string backupPath = Path.Combine(directory, "settings.json.bak");

    public async Task<SettingsRead> LoadAsync(CancellationToken token)
    {
        var (settings, missing) = await ReadAsync(path, token).ConfigureAwait(false);
        if (settings is not null)
        {
            return new(settings, SettingsState.Loaded);
        }

        var (backup, backupMissing) = await ReadAsync(backupPath, token).ConfigureAwait(false);
        if (backup is not null)
        {
            return new(backup, SettingsState.Recovered);
        }

        return new(GuardianSettings.Defaults, missing && backupMissing ? SettingsState.Defaults : SettingsState.Unavailable);
    }

    public async Task SaveAsync(GuardianSettings settings, CancellationToken token)
    {
        if (!settings.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), "Unsupported schema or refresh interval.");
        }
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(directory);

        // The lock file stays in place. The OS releases the exclusive handle on a crash.
        using var writeLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var (existing, missing) = await ReadAsync(path, token).ConfigureAwait(false);
        if (!missing && existing is null)
        {
            throw new InvalidDataException("Existing settings are invalid or inaccessible. Restore them before saving.");
        }
        if (JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJsonContext.Default.GuardianSettings).Length > MaxSettingsBytes)
            throw new InvalidDataException("Settings exceed 16 KiB.");
        if (existing == settings)
        {
            return;
        }

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var ownsTemporary = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous))
            {
                ownsTemporary = true;
                await JsonSerializer.SerializeAsync(stream, settings, SettingsJsonContext.Default.GuardianSettings, token)
                    .ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            token.ThrowIfCancellationRequested();
            if (missing)
            {
                File.Move(temporary, path);
            }
            else
            {
                File.Replace(temporary, path, settings.BackupSettings ? backupPath : null);
            }
            ownsTemporary = false;
        }
        finally
        {
            if (ownsTemporary)
            {
                File.Delete(temporary);
            }
        }
    }

    private static async Task<(GuardianSettings? Settings, bool Missing)> ReadAsync(string file, CancellationToken token)
    {
        try
        {
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                4096, FileOptions.Asynchronous);
            if (stream.Length is 0 or > MaxSettingsBytes)
            {
                return (null, false);
            }

            var settings = await JsonSerializer.DeserializeAsync(stream, SettingsJsonContext.Default.GuardianSettings, token)
                .ConfigureAwait(false);
            return (settings is { IsValid: true } ? settings : null, false);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (null, true);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return (null, false);
        }
    }
}

// Unknown members are ignored so a newer version or a manual annotation never
// invalidates settings or suspends automation. Bounds are still enforced by IsValid.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip)]
[JsonSerializable(typeof(GuardianSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
