using System.Diagnostics;

namespace AgentGuard.Integrations;

public sealed record Installation(string Agent, string? Executable, string? Version, string? Cli,
    string? Home, string[] Locations, int? WalFiles, int? ShmFiles, long? WalBytes);

public interface IAgentAdapter
{
    string Name { get; }
    string Command { get; }
    bool Candidate(string process);
    bool Matches(string path);
    Installation Discover(string profile, string local, string? cli, string? running);
}

public sealed class AgentAdapter(string name, string command, string folder, string[] indicators,
    string[] executableNames) : IAgentAdapter
{
    public string Name => name;
    public string Command => command;

    public bool Candidate(string process) => executableNames.Contains(process, StringComparer.OrdinalIgnoreCase);

    public bool Matches(string path)
    {
        if (!Candidate(Path.GetFileNameWithoutExtension(path)))
        {
            return false;
        }
        var directories = Path.GetDirectoryName(path)?.Split('\\') ?? [];
        return directories.Any(directory => indicators.Any(indicator =>
            directory.Equals(indicator, StringComparison.OrdinalIgnoreCase) ||
            directory.StartsWith(indicator + "_", StringComparison.OrdinalIgnoreCase) ||
            directory.StartsWith(indicator + "-", StringComparison.OrdinalIgnoreCase)));
    }

    public Installation Discover(string profile, string local, string? cli, string? running)
    {
        var codex = command == "codex";
        var custom = codex ? Environment.GetEnvironmentVariable("CODEX_HOME") : null;
        var home = codex && custom != null && Path.IsPathFullyQualified(custom) ? custom : Path.Combine(profile, folder);
        var desktop = Path.Combine(local, "Programs", name, name + ".exe");
        var exe = File.Exists(desktop) ? desktop : running ?? cli;
        string? version = null;
        if (exe != null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                version = FileVersionInfo.GetVersionInfo(exe).ProductVersion;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
            {
                version = null;
            }
        }

        if (codex && string.IsNullOrWhiteSpace(version) && exe != null)
        {
            var package = exe.Split('\\').FirstOrDefault(part =>
                part.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase));
            if (package != null && Version.TryParse(package.Split('_')[1], out var packageVersion))
            {
                version = packageVersion.ToString();
            }
        }

        string[] known = codex ? ["config.toml", "AGENTS.md", "hooks.json", "sessions"] :
            ["config", @"config\plugins", "antigravity", @"antigravity\conversations", "GEMINI.md"];
        var locations = known.Where(item => Path.Exists(Path.Combine(home, item))).ToArray();
        int? wal = null;
        int? shm = null;
        long? size = null;
        var conversations = new DirectoryInfo(Path.Combine(home, "antigravity", "conversations"));
        if (!codex && conversations.Exists && !conversations.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            try
            {
                wal = shm = 0;
                size = 0;
                foreach (var file in conversations.EnumerateFiles("*.db-*"))
                {
                    if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        continue;
                    }
                    if (file.Name.EndsWith(".db-wal", StringComparison.OrdinalIgnoreCase))
                    {
                        wal++;
                        size += file.Length;
                    }
                    if (file.Name.EndsWith(".db-shm", StringComparison.OrdinalIgnoreCase))
                    {
                        shm++;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                wal = shm = null;
                size = null;
            }
        }
        return new(name, exe, version, cli, Directory.Exists(home) ? home : null, locations, wal, shm, size);
    }
}

public sealed class AgentDetector
{
    public IAgentAdapter[] Adapters { get; } =
    [
        new AgentAdapter("Antigravity", "agy", ".gemini", ["antigravity", ".antigravity", "google.antigravity"],
            ["antigravity", "agy", "language_server", "language_server_windows_x64"]),
        new AgentAdapter("Codex", "codex", ".codex", ["codex", ".codex", "openai.codex", "openai.chatgpt"],
            ["codex", "codex-code-mode-host", "codex-computer-use-swift", "codex-app-server"])
    ];

    public static string? FindCli(string command)
    {
        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var directory = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory) || directory.StartsWith(@"\\", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (var suffix in new[] { ".exe", ".cmd", ".bat", ".ps1" })
            {
                var path = Path.Combine(directory, command + suffix);
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }
        return null;
    }
}
