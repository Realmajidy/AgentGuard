using System.Security.Cryptography;
using System.Text.Json;
using AgentGuard.Infrastructure.Filesystem;

namespace AgentGuard.Integrations;

public sealed class PluginInstaller(MaintenanceScope scope)
{
    public static string Target(string root, string agent)
    {
        MaintenanceScope.CheckPath(root);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException(root);
        }
        var relative = agent switch
        {
            "codex" when !File.Exists(Path.Combine(root, "AGENTS.override.md")) => "AGENTS.md",
            "antigravity" when Path.GetFileName(root).Equals(".gemini", StringComparison.OrdinalIgnoreCase)
                => @"config\rules\lean-ops.md",
            "antigravity" => @".agents\rules\lean-ops.md",
            "codex" => throw new InvalidDataException("AGENTS.override.md takes precedence. Review it manually."),
            _ => throw new InvalidDataException("Choose codex or antigravity.")
        };
        return MaintenanceScope.CheckPath(Path.Combine(root, relative));
    }

    private static string Rule(string agent)
    {
        var name = agent == "codex" ? "agents-block.md" : "lean-ops.md";
        using var resource = typeof(PluginInstaller).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Rule asset missing.");
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd();
    }

    private static byte[] Read(string path)
    {
        MaintenanceScope.CheckPath(path);
        if (!File.Exists(path))
        {
            return [];
        }
        if (new FileInfo(path).Length > 1024 * 1024)
        {
            throw new InvalidDataException("Rule file exceeds 1 MiB.");
        }
        return File.ReadAllBytes(path);
    }

    public string Apply(string root, string agent, string action, string? receipt = null)
    {
        var path = Target(root, agent);
        var existed = File.Exists(path);
        var before = Read(path);
        var remove = false;
        byte[] after;
        if (action == "restore")
        {
            var previous = scope.Receipt(receipt ?? "", "rules", path);
            using var doc = JsonDocument.Parse(Read(Path.Combine(previous, "plan.json")));
            var plan = doc.RootElement;
            if (plan.GetProperty("after").GetString() != Digest(before) || plan.GetProperty("removed").GetBoolean() == existed)
            {
                throw new InvalidOperationException("The instruction file changed since installation.");
            }
            remove = !plan.GetProperty("existed").GetBoolean();
            after = Read(Path.Combine(previous, "original.bin"));
            if (plan.GetProperty("before").GetString() != Digest(after))
            {
                throw new InvalidDataException("Rule backup verification failed.");
            }
        }
        else
        {
            if (action is not ("install" or "uninstall" or "validate" or "backup"))
            {
                throw new ArgumentException("Unknown rule operation.");
            }
            after = SafeMarkerEditor.Edit(before, action == "uninstall" ? null : Rule(agent));
            if (action == "validate")
            {
                return before.SequenceEqual(after) ? "Current" : "Missing or outdated";
            }
            if (action == "backup")
            {
                after = before;
            }
            else if (before.SequenceEqual(after))
            {
                return "Unchanged";
            }
            remove = action == "uninstall" && after.Length == 0;
        }

        if (existed)
        {
            MaintenanceScope.CheckExclusive(path);
        }
        var folder = scope.Begin("rules", path);
        var backup = Path.Combine(folder, "original.bin");
        using (var stream = new FileStream(backup, FileMode.CreateNew, FileAccess.Write))
        {
            stream.Write(before);
            stream.Flush(true);
        }
        if (MaintenanceScope.Hash(backup) != Digest(before))
        {
            throw new IOException("Backup verification failed.");
        }
        MaintenanceScope.Record(folder, "plan", new
        {
            action, existed, removed = remove || action == "backup" && !existed,
            before = Digest(before), after = Digest(after)
        });
        if (action != "backup")
        {
            scope.RequireIdle();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (existed != File.Exists(path) || !Read(path).SequenceEqual(before))
            {
                throw new IOException("Instruction file changed during review.");
            }
            if (remove)
            {
                File.Move(path, Path.Combine(folder, "removed.bin"));
            }
            else
            {
                var stage = Path.Combine(folder, "new.bin");
                File.WriteAllBytes(stage, after);
                if (existed)
                {
                    File.Replace(stage, path, Path.Combine(folder, "replaced.bin"));
                }
                else
                {
                    File.Move(stage, path);
                }
            }
            if (File.Exists(path) == remove || !Read(path).SequenceEqual(after))
            {
                throw new IOException($"Verification failed. Original preserved at {backup}.");
            }
        }
        MaintenanceScope.Record(folder, "completed", new { utc = DateTimeOffset.UtcNow });
        return Path.GetFileName(folder);
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
