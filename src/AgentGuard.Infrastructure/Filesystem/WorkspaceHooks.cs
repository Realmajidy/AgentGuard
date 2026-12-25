using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgentGuard.Infrastructure.Windows;

namespace AgentGuard.Infrastructure.Filesystem;

/// <summary>
/// Manages project and user hook entries for Codex and Antigravity. Existing entries are
/// preserved: only AgentGuard's own handlers are added, updated or removed.
/// </summary>
public sealed class WorkspaceHooks(string data, string daemon)
{
    private const string CodexMatcher = "Bash";
    private const string GoogleMatcher = "run_command|command_status|read_file";

    private static string Quote(string path) => "\"" + path + "\"";

    private string Command(string client)
    {
        var dll = MaintenanceScope.CheckPath(Path.ChangeExtension(daemon, "dll"));
        var root = MaintenanceScope.CheckPath(data);
        if (!File.Exists(dll)) throw new InvalidDataException("Missing AgentGuard daemon assembly.");
        return $"{Quote(RuntimePaths.DotnetExecutable())} {Quote(dll)} hook {client} {Quote(root)}";
    }

    private static JsonObject CodexGroup(string command) => new()
    {
        ["matcher"] = CodexMatcher,
        ["hooks"] = new JsonArray(new JsonObject
        {
            ["type"] = "command",
            ["command"] = command,
            ["timeout"] = 4
        })
    };

    private static JsonObject CodexRoot(string command) => new()
    {
        ["hooks"] = new JsonObject
        {
            ["PreToolUse"] = new JsonArray(CodexGroup(command)),
            ["PostToolUse"] = new JsonArray(CodexGroup(command))
        }
    };

    private static JsonObject GoogleEntry(string command) => new()
    {
        ["PostToolUse"] = new JsonArray(new JsonObject
        {
            ["matcher"] = GoogleMatcher,
            ["hooks"] = new JsonArray(new JsonObject
            {
                ["type"] = "command",
                ["command"] = command,
                ["timeout"] = 4
            })
        })
    };

    private static JsonObject GoogleRoot(string command) => new()
    {
        ["AgentGuard"] = GoogleEntry(command)
    };

    public string Manage(string project, string mode)
    {
        if (mode is not ("enable" or "disable" or "status")) throw new ArgumentException("Expected enable, disable or status.");
        if (!Directory.Exists(MaintenanceScope.CheckPath(project))) throw new DirectoryNotFoundException(project);
        return Combine(
            ApplyCodex(Path.Combine(project, ".codex", "hooks.json"), Command("codex"), mode, true),
            ApplyGoogle(Path.Combine(project, ".agents", "hooks.json"), Command("antigravity"), mode, true));
    }

    public string ManageUser(string home, string mode)
    {
        if (mode is not ("enable" or "disable" or "status")) throw new ArgumentException("Expected enable, disable or status.");
        if (!Directory.Exists(MaintenanceScope.CheckPath(home))) throw new DirectoryNotFoundException(home);
        return Combine(
            ApplyCodex(Path.Combine(home, ".codex", "hooks.json"), Command("codex"), mode, false),
            ApplyGoogle(Path.Combine(home, ".gemini", "config", "hooks.json"), Command("antigravity"), mode, false));
    }

    private static string Combine(string codex, string google) => "Codex · " + codex + "     Antigravity · " + google;

    private static string ApplyCodex(string target, string command, string mode, bool createParent)
    {
        var path = MaintenanceScope.CheckPath(target);
        if (!File.Exists(path))
        {
            if (mode != "enable") return "Off";
            if (!EnsureParent(path, createParent)) return "Profile missing";
            Write(path, CodexRoot(command));
            return "Configured";
        }
        if (ReadNode(path) is not JsonObject root) return "Custom file preserved";
        if (root["hooks"] is { } hooksNode && hooksNode is not JsonObject) return "Custom file preserved";
        var hooks = root["hooks"] as JsonObject;
        if (mode != "disable")
        {
            bool complete = true, stale = false;
            foreach (var name in new[] { "PreToolUse", "PostToolUse" })
            {
                if (hooks?[name] is not { } node) { complete = false; continue; }
                if (node is not JsonArray events) return "Custom file preserved";
                if (!HasCommand(events, command)) complete = false;
                if (IsAgentGuardCommand(events, "codex", command)) stale = true;
            }
            if (complete && !stale) return "Configured";
            if (mode == "status") return stale ? "Outdated" : "Off";
            if (hooks is null)
            {
                hooks = new JsonObject();
                root["hooks"] = hooks;
            }
            foreach (var name in new[] { "PreToolUse", "PostToolUse" })
            {
                var events = hooks[name] as JsonArray;
                if (events is null)
                {
                    events = new JsonArray();
                    hooks[name] = events;
                }
                RemoveAgentGuardEntries(events, "codex");
                events.Add(CodexGroup(command));
            }
            Write(path, root);
            return "Configured";
        }
        if (hooks is null || !IsAgentGuardCommand(root, "codex")) return "Off";
        foreach (var name in new[] { "PreToolUse", "PostToolUse" })
        {
            if (hooks[name] is not JsonArray events) continue;
            RemoveAgentGuardEntries(events, "codex");
            if (events.Count == 0) hooks.Remove(name);
        }
        if (hooks.Count == 0) root.Remove("hooks");
        if (root.Count == 0)
        {
            File.Delete(path);
            return "Removed";
        }
        Write(path, root);
        return "Removed";
    }

    private static string ApplyGoogle(string target, string command, string mode, bool createParent)
    {
        var path = MaintenanceScope.CheckPath(target);
        if (!File.Exists(path))
        {
            if (mode != "enable") return "Off";
            if (!EnsureParent(path, createParent)) return "Profile missing";
            Write(path, GoogleRoot(command));
            return "Configured";
        }
        if (ReadNode(path) is not JsonObject root) return "Custom file preserved";
        var expected = GoogleEntry(command);
        var existing = root["AgentGuard"];
        if (existing is not null)
        {
            bool exact = JsonNode.DeepEquals(existing, expected);
            if (!exact && !IsAgentGuardCommand(existing, "antigravity")) return "Custom file preserved";
            if (mode == "status") return exact ? "Configured" : "Outdated";
            if (mode == "enable")
            {
                if (exact) return "Configured";
                root["AgentGuard"] = expected;
                Write(path, root);
                return "Configured";
            }
            root.Remove("AgentGuard");
            if (root.Count == 0)
            {
                File.Delete(path);
                return "Removed";
            }
            Write(path, root);
            return "Removed";
        }
        if (mode != "enable") return "Off";
        root["AgentGuard"] = expected;
        Write(path, root);
        return "Configured";
    }

    private static bool HasCommand(JsonNode? node, string command)
    {
        if (node is JsonObject obj)
        {
            if (obj["command"] is JsonValue value && value.TryGetValue<string>(out var existing) && existing == command)
                return true;
            return obj.Any(pair => HasCommand(pair.Value, command));
        }
        return node is JsonArray array && array.Any(item => HasCommand(item, command));
    }

    /// <summary>
    /// True when the node contains an AgentGuard daemon hook for this client. When
    /// <paramref name="differentFrom"/> is supplied only commands different from it match,
    /// which lets an enable operation detect stale installation paths.
    /// </summary>
    private static bool IsAgentGuardCommand(JsonNode? node, string client, string? differentFrom = null)
    {
        if (node is JsonObject obj)
        {
            if (obj["command"] is JsonValue value && value.TryGetValue<string>(out var command) &&
                command.Contains("AgentGuard.Daemon", StringComparison.OrdinalIgnoreCase) &&
                command.Contains(" hook " + client + " ", StringComparison.OrdinalIgnoreCase) &&
                (differentFrom is null || command != differentFrom))
                return true;
            return obj.Any(pair => IsAgentGuardCommand(pair.Value, client, differentFrom));
        }
        return node is JsonArray array && array.Any(item => IsAgentGuardCommand(item, client, differentFrom));
    }

    private static void RemoveAgentGuardEntries(JsonArray events, string client)
    {
        for (int i = events.Count - 1; i >= 0; i--)
        {
            if (events[i] is not JsonObject group) continue;
            if (group["hooks"] is JsonArray handlers)
            {
                for (int h = handlers.Count - 1; h >= 0; h--)
                {
                    if (handlers[h] is JsonObject handler && IsAgentGuardCommand(handler, client))
                        handlers.RemoveAt(h);
                }
                if (handlers.Count == 0) events.RemoveAt(i);
            }
            else if (IsAgentGuardCommand(group, client))
            {
                events.RemoveAt(i);
            }
        }
    }

    private static JsonNode? ReadNode(string path)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool EnsureParent(string path, bool createParent)
    {
        var directory = Path.GetDirectoryName(path)!;
        if (Directory.Exists(directory)) return true;
        if (!createParent) return false;
        Directory.CreateDirectory(directory);
        MaintenanceScope.CheckPath(path);
        return true;
    }

    private static void Write(string path, JsonNode node)
    {
        var bytes = Encoding.UTF8.GetBytes(node.ToJsonString());
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var output = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes);
                output.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
