using System.Text;
using System.Text.RegularExpressions;
using AgentGuard.Core.Models;

namespace AgentGuard.Core.Tokens;

public sealed record ContextResult(string Text, Reduction Bytes, string[] Diagnostics);

public static partial class Optimizer
{
    public static readonly string[] Profiles = ["Conservative", "Balanced", "Aggressive", "Custom"];

    public static FilterOptions Options(string profile, int lines, int tail) => profile switch
    {
        "Conservative" => new(500, 60),
        "Balanced" => new(200, 30),
        "Aggressive" => new(60, 6, true),
        "Custom" when lines is >= 1 and <= 5000 && tail >= 0 && tail <= lines => new(lines, tail, true),
        _ => throw new ArgumentException("Choose a profile with 1–5000 lines and a tail within that limit.")
    };

    /// <summary>
    /// Single source of truth for resolving saved settings into filter options.
    /// The CLI, Playground and automatic hooks all use this mapping.
    /// </summary>
    public static FilterOptions FromSettings(GuardianSettings settings)
    {
        var profile = settings.Profile ?? (settings.TokenLines == 200 ? "Balanced" : "Custom");
        if (profile == "Custom")
        {
            var tail = settings.TokenTail ?? Math.Min(30, settings.TokenLines / 2);
            return Options("Custom", settings.TokenLines, tail);
        }
        return Options(profile, settings.TokenLines, 0);
    }

    [GeneratedRegex(@"(?i)\b(error|warning|fatal|panic|failed|failure|exception|denied|critical|traceback|timeout|assertion)\b|Exception\b")]
    private static partial Regex Issue();

    public static async Task<ContextResult> PreviewAsync(string text, FilterOptions options, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Paste a log or terminal output first.");
        text = text.ReplaceLineEndings("\n");
        if (Encoding.UTF8.GetByteCount(text) > 1024 * 1024) throw new ArgumentException("Use the CLI for input larger than 1 MiB.");
        using var source = new MemoryStream(Encoding.UTF8.GetBytes(text));
        using var output = new MemoryStream();
        var result = await OutputSanitizer.FilterAsync(source, output, options, token);
        var filtered = Encoding.UTF8.GetString(output.GetBuffer(), 0, (int)output.Length);
        using var reader = new StringReader(filtered);
        var issues = new List<string>();
        while (issues.Count < 100 && reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            if (Issue().IsMatch(line)) issues.Add(line);
        }
        return new(filtered, result, issues.ToArray());
    }
}
