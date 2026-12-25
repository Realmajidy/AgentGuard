using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentGuard.Core.Tokens;

public sealed record ProjectPolicy
{
    public string[] SkipDirectories { get; init; } =
        ["node_modules", "dist", "build", "bin", "obj", ".cache", ".next", "target", "tmp", "temp", "__pycache__"];
    public string[] SkipSuffixes { get; init; } =
        [".min.js", ".min.css", ".map", ".bundle.js", ".tmp", ".cache", ".pyc"];
    public string[] Include { get; init; } = [];
    public long LargeLockBytes { get; init; } = 65536;

    /// <summary>
    /// Loads the optional project-root .agentguard.json. Missing files use defaults;
    /// oversized or malformed files are reported instead of being silently ignored.
    /// </summary>
    public static ProjectPolicy Load(string root)
    {
        var file = Path.Combine(root, ".agentguard.json");
        if (!File.Exists(file)) return new ProjectPolicy();
        if (new FileInfo(file).Length > 65536)
        {
            throw new InvalidDataException("Project policy exceeds 64 KiB.");
        }
        ProjectPolicy policy;
        try
        {
            policy = JsonSerializer.Deserialize<ProjectPolicy>(File.ReadAllBytes(file), PolicyOptions)
                ?? throw new InvalidDataException("Invalid project policy.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid project policy.", ex);
        }
        policy.Validate();
        return policy;
    }

    private static readonly JsonSerializerOptions PolicyOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private void Validate()
    {
        if (LargeLockBytes < 0 || SkipDirectories == null || SkipSuffixes == null || Include == null ||
            SkipDirectories.Concat(SkipSuffixes).Concat(Include).Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("Invalid project policy.");
        }
    }

    public string Recommend(string relativePath, long? bytes)
    {
        Validate();
        var path = relativePath.Replace('\\', '/');
        var parts = path.Split('/');
        if (path.Contains(':') || parts.Any(part => part is "" or "." or ".."))
        {
            throw new InvalidDataException("Use a project-relative path.");
        }
        if (Include.Any(item => item.Replace('\\', '/').Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            return "Include by project preference";
        }
        if (parts.SkipLast(1).Any(part => SkipDirectories.Contains(part, StringComparer.OrdinalIgnoreCase)))
        {
            return "Skip by default · dependency, build or cache directory";
        }
        if (SkipSuffixes.Any(suffix => path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
        {
            return "Skip by default · generated or temporary asset";
        }
        if (bytes >= LargeLockBytes && parts[^1].ToLowerInvariant() is
            "package-lock.json" or "yarn.lock" or "pnpm-lock.yaml" or "cargo.lock" or "poetry.lock" or "uv.lock")
        {
            return "Skip by default · large lockfile";
        }
        return "Review if relevant";
    }
}
