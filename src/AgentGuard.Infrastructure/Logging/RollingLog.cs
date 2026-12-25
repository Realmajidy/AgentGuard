using System.Text;

namespace AgentGuard.Infrastructure.Logging;

public enum LifecycleEvent { Started, Stopped, ConfigurationRecovered, ConfigurationUnavailable, DaemonFailed }

public sealed class RollingLog(string directory, TimeProvider timeProvider)
{
    public const int MaxBytes = 2 * 1024 * 1024;
    private readonly object gate = new();
    private readonly string path = Path.Combine(directory, "agentguard.log");

    public void Write(LifecycleEvent entry)
    {
        var line = FormattableString.Invariant($"{timeProvider.GetUtcNow():O} {entry}{Environment.NewLine}");
        var bytes = Encoding.UTF8.GetBytes(line);

        lock (gate)
        {
            Directory.CreateDirectory(directory);
            var current = new FileInfo(path);
            if (current.Exists && current.Length + bytes.Length > MaxBytes)
            {
                File.Move(path, path + ".1", overwrite: true);
            }

            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            stream.Write(bytes);
        }
    }
}
