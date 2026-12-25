using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgentGuard.Core.Tokens;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Ipc;
using AgentGuard.Infrastructure.Storage;
using AgentGuard.Infrastructure.Windows;
using AgentGuard.Integrations;

namespace AgentGuard.Daemon.Hosting;

internal static class TokenCommands
{
    public static bool Handles(string command) => command is "sanitize" or "run" or "recommend" or
        "handoff" or "/handoff" or "efficiency-report" or "/efficiency-report" or "skills";

    public static async Task<int> RunAsync(string[] args, string data)
    {
        using var stop = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        Console.CancelKeyPress += handler;
        try
        {
            return await ExecuteAsync(args, data, stop.Token);
        }
        catch (OperationCanceledException)
        {
            return 130;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
            UnauthorizedAccessException or ArgumentException or JsonException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"AgentGuard: {ex.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= handler;
        }
    }

    private static async Task<int> ExecuteAsync(string[] args, string data, CancellationToken token)
    {
        if (args is ["skills", _, "validate"] ||
            args is ["skills", _, "install" or "uninstall", "--apply"])
        {
            Console.WriteLine(SkillInstaller.Apply(args[1], Environment.ProcessPath!, args[2]));
            return 0;
        }
        if (args is ["recommend", var root, .. var paths] && paths.Length > 0)
        {
            Recommend(root, paths);
            return 0;
        }
        if (args is ["efficiency-report" or "/efficiency-report"])
        {
            await ReportAsync(new EfficiencyStore(data).Load(), token);
            return 0;
        }
        if (args is ["handoff" or "/handoff"])
        {
            var bytes = new byte[65537];
            var count = await Console.OpenStandardInput().ReadAtLeastAsync(bytes, bytes.Length, false, token);
            if (count == bytes.Length)
            {
                throw new InvalidDataException("Handoff JSON exceeds 64 KiB.");
            }
            var input = JsonSerializer.Deserialize(bytes.AsSpan(0, count), TokenJson.Default.Handoff)
                ?? throw new InvalidDataException("Missing handoff input.");
            var text = input.Format();
            await Console.OpenStandardOutput().WriteAsync(Encoding.UTF8.GetBytes(text + Environment.NewLine), token);
            await RecordAsync(data, null, token);
            return 0;
        }
        if (args[0] is not ("sanitize" or "run"))
        {
            throw new ArgumentException("Invalid arguments. See docs/TOKEN_GUARDIAN.md.");
        }

        var separator = Array.IndexOf(args, "--");
        if ((args[0] == "run") != (separator > 0))
        {
            throw new ArgumentException("Use sanitize for stdin or run [options] -- executable [arguments].");
        }
        var preferences = (await new AgentGuard.Infrastructure.Storage.JsonSettingsStore(data).LoadAsync(token)).Settings;
        var preset = Optimizer.FromSettings(preferences);
        var max = preset.MaxLines;
        int? tail = null;
        var summary = false;
        var record = preferences.RecordEfficiency;
        var log = false;
        var raw = false;
        var end = separator > 0 ? separator : args.Length;
        for (var i = 1; i < end; i++)
        {
            switch (args[i])
            {
                case "--log": log = true; break;
                case "--raw": raw = true; break;
                case "--summary": summary = true; break;
                case "--no-stats": record = false; break;
                case "--lines" when i + 1 < end && int.TryParse(args[i + 1], out max):
                    i++;
                    break;
                case "--tail" when i + 1 < end && int.TryParse(args[i + 1], out var value):
                    tail = value;
                    i++;
                    break;
                default: throw new ArgumentException("Invalid filter option or value.");
            }
        }

        var options = new FilterOptions(max, tail ?? Math.Min(preset.Tail, max / 2), !raw && (log || preset.Log), raw);
        var exit = 0;
        Reduction stats;
        if (separator > 0)
        {
            (exit, stats) = await FilteredProcess.RunAsync(args[(separator + 1)..], options,
                Console.OpenStandardOutput(), Console.OpenStandardError(), token);
        }
        else
        {
            stats = await OutputSanitizer.FilterAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), options, token);
        }
        if (record)
        {
            await RecordAsync(data, stats, token);
        }
        if (summary)
        {
            Console.Error.WriteLine($"[AgentGuard: {stats.InputBytes} -> {stats.OutputBytes} bytes, " +
                $"{stats.Repeated} repetitive, {stats.Omitted} omitted, {stats.Bypassed} streams bypassed]");
        }
        return exit;
    }

    private static void Recommend(string root, string[] paths)
    {
        MaintenanceScope.CheckPath(root);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException(root);
        }
        MaintenanceScope.CheckPath(Path.Combine(root, ".agentguard.json"));
        var policy = ProjectPolicy.Load(root);
        foreach (var item in paths)
        {
            var path = item.Replace('/', '\\');
            if (Path.IsPathRooted(path))
            {
                throw new InvalidDataException("Expected a relative project path.");
            }
            var info = new FileInfo(MaintenanceScope.CheckPath(Path.Combine(root, path)));
            Console.WriteLine($"{item}    {policy.Recommend(item, info.Exists ? info.Length : null)}");
        }
    }

    private static async Task RecordAsync(string data, Reduction? reduction, CancellationToken token)
    {
        try
        {
            await new EfficiencyStore(data).RecordAsync(reduction, token);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            JsonException or OverflowException or ArgumentException)
        {
            Console.Error.WriteLine($"AgentGuard counters unavailable ({ex.GetType().Name}).");
        }
    }

    private static async Task ReportAsync(EfficiencyTotals stats, CancellationToken token)
    {
        var bytes = stats.Bytes;
        Console.WriteLine($"Filter runs {stats.Runs}    Handoffs {stats.Handoffs}    Bypassed streams {bytes.Bypassed}");
        Console.WriteLine($"Measured input {bytes.InputBytes} bytes    Sanitized output {bytes.OutputBytes} bytes");
        Console.WriteLine($"Repetitive lines removed {bytes.Repeated}    Other omitted lines {bytes.Omitted}");
        Console.WriteLine($"Estimated Context Reduction    {bytes.Saved} fewer bytes, ~{bytes.EstimatedTokens} tokens (4 bytes/token)");
        Console.WriteLine("Provider-reported token usage unavailable");
        try
        {
            var status = await new DaemonPipeClient(LocalIpc.PipeName).FetchStatusAsync(token);
            if (status.Monitoring is { Error: null } monitoring)
            {
                Console.WriteLine($"Observed Process Write I/O {monitoring.SessionWrites} bytes since daemon start");
                Console.WriteLine($"Active processes {monitoring.TotalProcesses}    Anomalies {monitoring.AlertCount}");
                foreach (var agent in monitoring.Agents)
                {
                    Console.WriteLine($"{agent.Name}    {agent.RunningCount} processes    WAL bytes {agent.WalBytes?.ToString() ?? "unavailable"}");
                }
            }
            else
            {
                Console.WriteLine("Agent activity unavailable");
            }
            if (status.Storage is { Drives.Length: > 0 } storage)
            {
                foreach (var disk in storage.Drives)
                {
                    Console.WriteLine($"{disk.Model}    {disk.Health}    {disk.Source}");
                }
            }
            else
            {
                Console.WriteLine("Disk health unavailable");
            }
        }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is IOException or InvalidDataException or
            UnauthorizedAccessException or OperationCanceledException or NotSupportedException or JsonException)
        {
            Console.WriteLine($"Agent activity and disk health unavailable ({ex.GetType().Name})");
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(Handoff))]
internal sealed partial class TokenJson : JsonSerializerContext;
