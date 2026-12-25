namespace AgentGuard.Core.Tokens;

public sealed record Handoff(string? Goal, string? Completed, string? ModifiedFiles, string? Decisions,
    string? KnownIssues, string? NextAction)
{
    public string Format()
    {
        if (string.IsNullOrWhiteSpace(Goal) || string.IsNullOrWhiteSpace(NextAction))
        {
            throw new InvalidDataException("A verified goal and next action are required.");
        }
        // Six headings + 184 content words keep the output under 200 whitespace-separated words.
        return string.Join(Environment.NewLine,
            Section("Goal", Goal, 24),
            Section("Completed work", Completed, 36),
            Section("Modified files", ModifiedFiles, 32),
            Section("Key decisions", Decisions, 28),
            Section("Known issues", KnownIssues, 28),
            Section("Next exact action", NextAction, 36));
    }

    private static string Section(string heading, string? value, int limit)
    {
        var words = (string.IsNullOrWhiteSpace(value) ? "Unverified" : value)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > limit)
        {
            throw new InvalidDataException($"Shorten '{heading}' to at most {limit} words.");
        }
        return $"**{heading}**  {string.Join(' ', words)}";
    }
}
