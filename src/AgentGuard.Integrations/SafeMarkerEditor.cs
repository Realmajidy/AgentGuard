using System.Text;

namespace AgentGuard.Integrations;

public static class SafeMarkerEditor
{
    public const string Start = "<!-- AGENTGUARD:START v1.0 -->";
    public const string End = "<!-- AGENTGUARD:END -->";

    public static byte[] Edit(byte[] bytes, string? content)
    {
        Encoding encoding = bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble) ? new UnicodeEncoding(false, true, true) :
            bytes.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble) ? new UnicodeEncoding(true, true, true) :
            new UTF8Encoding(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), true);
        var text = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        if (text.Contains('\0') || content?.Contains("AGENTGUARD:", StringComparison.OrdinalIgnoreCase) == true)
        {
            throw new InvalidDataException("Unsupported encoding or nested marker.");
        }

        var start = text.IndexOf(Start, StringComparison.Ordinal);
        var end = text.IndexOf(End, StringComparison.Ordinal);
        var count = text.ToUpperInvariant().Split("AGENTGUARD:", StringSplitOptions.None).Length - 1;
        if (text.Contains("<!-- AGENTGUARD", StringComparison.OrdinalIgnoreCase) && count == 0 ||
            count != 0 && (count != 2 || start < 0 || end < start ||
            start > 0 && text[start - 1] != '\n' ||
            text[start + Start.Length] is not ('\r' or '\n') || text[end - 1] != '\n' ||
            end + End.Length < text.Length && text[end + End.Length] is not ('\r' or '\n')))
        {
            throw new InvalidDataException("Malformed, duplicated or conflicting AgentGuard markers.");
        }

        var block = content == null ? "" : Start + newline + content.Trim().ReplaceLineEndings(newline) + newline + End;
        if (start >= 0)
        {
            text = text[..start] + block + text[(end + End.Length)..];
        }
        else if (content != null)
        {
            text += (text.Length == 0 || text.EndsWith('\n') ? "" : newline) + block;
        }
        return [.. encoding.Preamble, .. encoding.GetBytes(text)];
    }
}
