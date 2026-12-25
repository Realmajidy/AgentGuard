namespace AgentGuard.Infrastructure.Windows;

/// <summary>
/// Resolves the dotnet host used for hook and CLI commands without assuming one drive.
/// </summary>
public static class RuntimePaths
{
    public static string DotnetExecutable()
    {
        var configured = Environment.GetEnvironmentVariable("AGENTGUARD_DOTNET");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return Path.GetFullPath(configured);
        }

        foreach (var variable in new[] { "DOTNET_ROOT_X64", "DOTNET_ROOT" })
        {
            var root = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrWhiteSpace(root)) continue;
            var candidate = Path.Combine(root, "dotnet.exe");
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }

        // Check a portable Component\dotnet directory beside the application drive when present.
        var drive = Path.GetPathRoot(AppContext.BaseDirectory);
        if (!string.IsNullOrEmpty(drive))
        {
            var portable = Path.Combine(drive, "Component", "dotnet", "dotnet.exe");
            if (File.Exists(portable)) return portable;
        }

        return FindOnPath("dotnet.exe")
            ?? throw new FileNotFoundException("dotnet.exe was not found. Install the .NET runtime, set DOTNET_ROOT or set AGENTGUARD_DOTNET.");
    }

    public static string? FindOnPath(string executable)
    {
        foreach (var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var directory = entry.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory) || directory.StartsWith(@"\\", StringComparison.Ordinal))
            {
                continue;
            }
            var path = Path.Combine(directory, executable);
            if (File.Exists(path))
            {
                return Path.GetFullPath(path);
            }
        }
        return null;
    }
}
