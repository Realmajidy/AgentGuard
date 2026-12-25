using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Storage;
using AgentGuard.Infrastructure.Windows;

namespace AgentGuard.Daemon.Hosting;

internal static class OutputHook
{
    // Rewrite only single, literal, read-only log reads. No switches, interpolation, pipelines or wildcards.
    private static readonly Regex LogRead = new(
        @"\A(?:Get-Content|cat|type) +(?:[a-z]:[\\/])?(?:\.?[\\/])?(?:[a-z0-9_][a-z0-9_.-]*[\\/])*[a-z0-9_][a-z0-9_.-]*\.log\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static async Task<int> Pipe(string directory)
    {
        using var input = Console.OpenStandardInput();
        using var output = Console.OpenStandardOutput();
        return await Pipe(input, output, directory);
    }

    internal static async Task<int> Pipe(Stream input, Stream output, string directory)
    {
        var buffer = new byte[1048577];
        var count = await input.ReadAtLeastAsync(buffer, buffer.Length, false);
        byte[]? filtered = null;
        if (count < buffer.Length && count >= 512)
        {
            try
            {
                var text = new UTF8Encoding(false, true).GetString(buffer, 0, count);
                var payload = JsonSerializer.SerializeToUtf8Bytes(new { hook_event_name = "PostToolUse", tool_name = "Bash", tool_response = text });
                using var source = new MemoryStream(payload);
                using var response = JsonDocument.Parse(await Handle(source, "codex", MaintenanceScope.CheckPath(directory), default));
                if (Field(response.RootElement, "stopReason") is string compact) filtered = Encoding.UTF8.GetBytes(compact);
            }
            catch (Exception) { /* Return the original bytes on incompatible input. */ }
        }
        if (filtered != null) await output.WriteAsync(filtered);
        else
        {
            await output.WriteAsync(buffer.AsMemory(0, count));
            if (count == buffer.Length)
            {
                await input.CopyToAsync(output);
            }
        }
        // An empty stdin usually means the upstream read failed. Report failure instead of success.
        return count == 0 ? 1 : 0;
    }

    private static bool GoogleLog(JsonElement call)
    {
        if (Field(call, "name") != "read_file" || !call.TryGetProperty("args", out var args) ||
            args.ValueKind != JsonValueKind.Object) return false;
        return Field(args, "Path")?.Trim('"').EndsWith(".log", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static ContextResult Numbered(string text, int tail)
    {
        // Keep original line numbers, diagnostics and the complete tail. Never trim unrelated file content.
        var lines = text.Split('\n');
        var result = new List<string>();
        int removed = 0;
        string? last = null;
        foreach (var line in lines)
        {
            int colon = line.IndexOf(':');
            string? body = colon is > 0 and < 10 && int.TryParse(line.AsSpan(0, colon), out _) ? line[(colon + 1)..].TrimStart() : null;
            if (body != null && body == last && result.Count > 0 && result.Count + removed < lines.Length - tail &&
                OutputSanitizer.Repeatable(body)) { removed++; continue; }
            result.Add(line);
            last = body;
        }
        var compact = string.Join('\n', result);
        return new(compact, new(Encoding.UTF8.GetByteCount(text), Encoding.UTF8.GetByteCount(compact), removed, 0, 0), []);
    }

    internal static async Task<int> Run(string client, string directory)
    {
        string response = "{}";
        try
        {
            using var timeout = new CancellationTokenSource(2400);
            response = await Handle(Console.OpenStandardInput(), client, MaintenanceScope.CheckPath(directory), timeout.Token);
        }
        catch (Exception) { /* Fail open without exposing the event. */ }
        Console.Write(response);
        return 0;
    }

    private static string? Field(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryObject(JsonElement obj, string name, out JsonElement value)
    {
        value = default;
        return obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out value) &&
            value.ValueKind == JsonValueKind.Object;
    }

    private static bool TryExitCode(JsonElement obj, string name, out bool present)
    {
        present = false;
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var value)) return true;
        present = true;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var code) && code == 0;
    }

    internal static async Task<string> Handle(Stream input, string client, string root, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int n;
        while ((n = await input.ReadAsync(chunk, token)) > 0)
        {
            if (buffer.Length + n > 4 * 1024 * 1024) return "{}";
            buffer.Write(chunk, 0, n);
        }
        buffer.Position = 0;
        using var doc = await JsonDocument.ParseAsync(buffer, cancellationToken: token);
        var e = doc.RootElement;
        if (client == "codex" && Field(e, "hook_event_name") == "PreToolUse" && Field(e, "tool_name") == "Bash")
        {
            if (!TryObject(e, "tool_input", out var toolInput)) return "{}";
            var cmd = Field(toolInput, "command");
            if (cmd is not { Length: <= 512 } || !LogRead.IsMatch(cmd)) return "{}";
            var dll = typeof(OutputHook).Assembly.Location;
            string dotnet;
            try { dotnet = RuntimePaths.DotnetExecutable(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "{}"; }
            if (!File.Exists(dotnet) || !File.Exists(dll)) return "{}";
            var prefs = await new JsonSettingsStore(root).LoadAsync(token);
            if (prefs.Settings.PauseOptimization || prefs.State is SettingsState.Unavailable or SettingsState.Recovered) return "{}";
            // Only the command text is rewritten. Permission review stays with the client.
            var command = cmd + " | " + Quote(dotnet) + " " + Quote(dll) + " filter-log " + Quote(root);
            return JsonSerializer.Serialize(new { hookSpecificOutput = new { hookEventName = "PreToolUse", updatedInput = new { command } } });
        }
        string? text;
        bool file = false;
        var prefix = "";
        if (client == "codex" && Field(e, "hook_event_name") == "PostToolUse" && Field(e, "tool_name") == "Bash")
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("tool_response", out var result)) return "{}";
            if (result.ValueKind == JsonValueKind.Object)
            {
                var metadata = result.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object ? meta : result;
                if (!TryExitCode(metadata, "exit_code", out var hasMetadataExit)) return "{}";
                if (hasMetadataExit) prefix = "Exit 0. ";
                if (!TryExitCode(result, "exit_code", out _)) return "{}";
                if (!string.IsNullOrEmpty(Field(result, "stderr"))) return "{}";
                if (result.TryGetProperty("session_id", out var id) && id.ValueKind != JsonValueKind.Null) return "{}";
            }
            text = result.ValueKind == JsonValueKind.String ? result.GetString() : Field(result, "output") ?? Field(result, "stdout");
        }
        else if (client == "antigravity" && Field(e, "hookEventName") == "PostToolUse" &&
                 string.IsNullOrEmpty(Field(e, "error")) && TryObject(e, "toolCall", out var call) &&
                 (Field(call, "name") is "run_command" or "command_status" || (file = GoogleLog(call))))
            text = Field(e, "result");
        else return "{}";
        if (text is not { Length: >= 512 and <= 1048576 } || text.Contains('\0')) return "{}";
        var settings = await new JsonSettingsStore(root).LoadAsync(token);
        if (settings.State is SettingsState.Unavailable or SettingsState.Recovered || settings.Settings.PauseOptimization) return "{}";
        var s = settings.Settings;
        // Automatic filtering always requires recognizable log output, even for Aggressive or Custom profiles.
        var options = Optimizer.FromSettings(s) with { Log = false };
        if (text.StartsWith("AgentGuard condensed ", StringComparison.Ordinal)) return "{}";
        var preview = file ? Numbered(text, options.Tail) : await Optimizer.PreviewAsync(text, options, token);
        var b = preview.Bytes;
        if (b.Saved < 256 || b.Repeated + b.Omitted == 0) return "{}";
        var compact = $"{prefix}AgentGuard condensed {b.Repeated + b.Omitted} log lines.\n" + preview.Text;
        b = b with { OutputBytes = Encoding.UTF8.GetByteCount(compact) };
        var output = client == "codex"
            ? JsonSerializer.Serialize(new { @continue = false, stopReason = compact })
            : JsonSerializer.Serialize(new { overwriteResult = compact });
        if (s.RecordEfficiency)
        {
            try { await new EfficiencyStore(root).RecordAsync(b, token, client); }
            catch (Exception) { /* Ledger failures must not prevent filtering. */ }
        }
        return output;
    }

    private static string Quote(string path) => "\"" + path + "\"";
}
