using System.Text;
using System.Text.RegularExpressions;

namespace AgentGuard.Core.Tokens;

public sealed record FilterOptions(int MaxLines = 200, int Tail = 30, bool Log = false, bool Raw = false)
{
    public void Validate()
    {
        if (MaxLines is < 1 or > 100000 || Tail < 0 || Tail > MaxLines || Log && Raw)
        {
            throw new ArgumentException("Expected 1–100000 lines, a tail within that limit and one input mode.");
        }
    }
}

public readonly record struct Reduction(long InputBytes, long OutputBytes, long Repeated, long Omitted, long Bypassed)
{
    public long Saved => Math.Max(0, InputBytes - OutputBytes);
    public long EstimatedTokens => Saved / 4;

    public static Reduction operator +(Reduction first, Reduction second) => new(
        first.InputBytes + second.InputBytes, first.OutputBytes + second.OutputBytes,
        first.Repeated + second.Repeated, first.Omitted + second.Omitted, first.Bypassed + second.Bypassed);
}

public static partial class OutputSanitizer
{
    public static bool Repeatable(string line) => LogLine().IsMatch(line) && !Diagnostic().IsMatch(line);
    // Bounded buffering permits byte-exact fallback for invalid UTF-8 anywhere in the stream.
    public const int Limit = 8 * 1024 * 1024;
    private static readonly UTF8Encoding Strict = new(false, true);

    [GeneratedRegex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)|[@-_])|[\x00-\x08\x0B\x0C\x0E-\x1F\x7F]")]
    private static partial Regex Escapes();

    [GeneratedRegex(@"(?i)\b(?:errors?|warn(?:ing)?s?|fail(?:ed|ure|ures)?|fatal|panic|exception|traceback|stack trace|aborted|critical|denied|timed out|caused by|assertion|total|summary|skipped|succeeded|passed|finished|completed|duration)\b|Exception\b|^\s*(?:at |File |-->|\^|[|])|:\d+:\d+")]
    private static partial Regex Diagnostic();

    [GeneratedRegex(@"^\s*(?:PASS\b|ok\s+|✓|✔|\[PASS\])")]
    private static partial Regex Passing();

    [GeneratedRegex(@"(?i)^\s*(?:\[(?:info|debug|trace|build|test)\]|info\b|debug\b|building\b|compiling\b|restoring\b|downloading\b|installing\b|\d{1,3}%|[⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏])")]
    private static partial Regex LogLine();

    [GeneratedRegex(@"(?i)^\s*(?:[{}\[\]""']|\x60{3}|#(?:include|!|define)|//|/\*|(?:using|namespace|import|from|class|function|def|let|const|var|public|private|return|package)\s)|[;{}]\s*$")]
    private static partial Regex Structured();

    public static async Task<Reduction> FilterAsync(Stream input, Stream output, FilterOptions options,
        CancellationToken token = default)
    {
        options.Validate();
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        long count = 0;
        var bypass = options.Raw;
        int read;
        while ((read = await input.ReadAsync(chunk, token)) > 0)
        {
            count += read;
            if (!bypass && (count > Limit || chunk.AsSpan(0, read).Contains((byte)0)))
            {
                bypass = true;
                buffer.Position = 0;
                await buffer.CopyToAsync(output, token);
            }
            if (bypass)
            {
                await output.WriteAsync(chunk.AsMemory(0, read), token);
            }
            else
            {
                buffer.Write(chunk, 0, read);
            }
        }
        if (bypass)
        {
            return new(count, count, 0, 0, count > 0 ? 1 : 0);
        }

        string? text;
        try
        {
            text = Strict.GetString(buffer.GetBuffer(), 0, (int)count);
        }
        catch (DecoderFallbackException)
        {
            text = null;
        }
        var result = text == null ? null : Compress(text, options, token);
        if (result == null || Strict.GetByteCount(result.Value.Output) >= count)
        {
            buffer.Position = 0;
            await buffer.CopyToAsync(output, token);
            return new(count, count, 0, 0, result == null && count > 0 ? 1 : 0);
        }

        var bytes = Strict.GetBytes(result.Value.Output);
        await output.WriteAsync(bytes, token);
        return new(count, bytes.Length, result.Value.Repeated, result.Value.Omitted, 0);
    }

    private static (string Output, int Repeated, int Omitted)? Compress(string text, FilterOptions options,
        CancellationToken token)
    {
        if (text.Length == 0 || text.Count(c => c is '\n' or '\r') > 300000)
        {
            return null;
        }
        var cleaned = Escapes().Replace(text, "");
        var first = cleaned.AsSpan().TrimStart('\uFEFF').TrimStart();
        if (first.StartsWith("{") || first.StartsWith("\"") ||
            first.StartsWith("[") && !LogLine().IsMatch(first) && !Passing().IsMatch(first))
        {
            return null;
        }
        var lines = new List<string>();
        var recognized = false;
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        // Split on LF first to distinguish overwritten progress frames from log records.
        foreach (var record in cleaned.Replace("\r\n", "\n").Split('\n'))
        {
            token.ThrowIfCancellationRequested();
            var value = record.TrimStart('\uFEFF');
            if (record.Length > 65536 || Structured().IsMatch(value) &&
                !(value.TrimStart().StartsWith('[') && (LogLine().IsMatch(value) || Passing().IsMatch(value))))
            {
                return null;
            }
            recognized |= LogLine().IsMatch(value) || Passing().IsMatch(value) ||
                cleaned.Length != text.Length && Diagnostic().IsMatch(value);
            if (record.Trim() is "⠋" or "⠙" or "⠹" or "⠸" or "⠼" or "⠴" or "⠦" or "⠧" or "⠇" or "⠏")
            {
                continue;
            }
            if (!record.Contains('\r'))
            {
                lines.Add(record);
                continue;
            }

            var frames = record.TrimEnd('\r').Split('\r');
            for (var index = 0; index < frames.Length; index++)
            {
                if (Diagnostic().IsMatch(frames[index]) || index == frames.Length - 1)
                {
                    lines.Add(frames[index]);
                }
            }
        }
        if (!options.Log && !recognized)
        {
            return null;
        }
        if (cleaned.EndsWith('\n'))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var result = new List<string>();
        var repeated = 0;
        var omitted = 0;
        var previousPass = false;
        var tailStart = Math.Max(0, lines.Count - options.Tail);
        var ordinary = 0;
        var trace = false;
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var pass = Passing().IsMatch(line);
            var important = Diagnostic().IsMatch(line);
            if (important)
            {
                trace = true;
            }
            else if (line.Length == 0 || pass || LogLine().IsMatch(line))
            {
                trace = false;
            }
            if (index >= tailStart || important || trace || line.Length > 0 && char.IsWhiteSpace(line[0]))
            {
                result.Add(line);
            }
            else if (index > 0 && (pass && previousPass || line == lines[index - 1]))
            {
                repeated++;
            }
            else if (ordinary >= options.MaxLines - Math.Min(lines.Count, options.Tail))
            {
                omitted++;
            }
            else
            {
                ordinary++;
                result.Add(line);
            }
            previousPass = pass;
        }
        var output = string.Join(newline, result);
        if (cleaned.EndsWith('\n') && result.Count > 0)
        {
            output += newline;
        }
        return (output, repeated, omitted);
    }
}
