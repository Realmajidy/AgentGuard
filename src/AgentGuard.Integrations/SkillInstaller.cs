using System.Text;
using AgentGuard.Infrastructure.Filesystem;

namespace AgentGuard.Integrations;

public static class SkillInstaller
{
    private static readonly string[] Names = ["handoff", "efficiency-report"];

    public static string Apply(string project, string executable, string action)
    {
        MaintenanceScope.CheckPath(project);
        MaintenanceScope.CheckPath(executable);
        if (!Directory.Exists(project) || !File.Exists(executable) || action is not ("install" or "validate" or "uninstall"))
        {
            throw new InvalidDataException("Expected an existing project, executable and valid skill action.");
        }
        var entries = Names.Select(name =>
        {
            var path = MaintenanceScope.CheckPath(Path.Combine(project, ".agents", "skills", name, "SKILL.md"));
            using var resource = typeof(SkillInstaller).Assembly.GetManifestResourceStream(name + ".skill")
                ?? throw new InvalidDataException("Missing skill asset.");
            using var reader = new StreamReader(resource);
            var expected = Encoding.UTF8.GetBytes(reader.ReadToEnd().TrimEnd() +
                $"\n\nLocal AgentGuard executable: {executable}\n");
            if (File.Exists(path) && (new FileInfo(path).Length != expected.Length ||
                !File.ReadAllBytes(path).SequenceEqual(expected)))
            {
                throw new InvalidDataException($"Existing skill differs. Review {path} before continuing.");
            }
            return (path, expected);
        }).ToArray();

        if (action == "validate")
        {
            return entries.All(item => File.Exists(item.path)) ? "Current" : "Missing";
        }

        foreach (var (path, expected) in entries)
        {
            if (action == "install" && !File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var stage = path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllBytes(stage, expected);
                    File.Move(stage, path);
                }
                finally
                {
                    File.Delete(stage);
                }
            }
            if (action == "uninstall" && File.Exists(path))
            {
                MaintenanceScope.CheckExclusive(path);
                if (!File.ReadAllBytes(path).SequenceEqual(expected))
                {
                    throw new IOException("Skill changed during removal.");
                }
                File.Move(path, path + "." + Guid.NewGuid().ToString("N") + ".bak");
            }
        }
        return action == "install" ? "Skills installed" : "Skills removed. Existing copies retained as .bak files.";
    }
}
