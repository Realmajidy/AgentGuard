namespace AgentGuard.Core.Models;

/// <summary>
/// Canonical local fixed-drive path policy shared by settings and maintenance commands.
/// Network (UNC/device) paths, alternate data streams, relative segments and trailing
/// dots or spaces are rejected so later path checks cannot be confused.
/// </summary>
public static class LocalPathPolicy
{
    public const int MaxLength = 240;

    private static readonly char[] InvalidNameCharacters = ['<', '>', '"', '|', '?', '*'];

    public static bool IsValid(string? path)
    {
        if (path is not { Length: > 3 and <= MaxLength }) return false;
        if (!char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\') return false;
        if (path.Contains('/') || path.AsSpan(3).Contains(':')) return false;
        if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || path.IndexOfAny(InvalidNameCharacters) >= 0) return false;
        foreach (var part in path.Split('\\').Skip(1))
        {
            if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || part is "." or "..") return false;
        }
        return true;
    }
}
