using System.Diagnostics;
using AgentGuard.Core.Tokens;

namespace AgentGuard.Infrastructure.Windows;

public static class FilteredProcess
{
    public static async Task<(int ExitCode, Reduction Stats)> RunAsync(string[] command, FilterOptions options,
        Stream output, Stream errors, CancellationToken token)
    {
        options.Validate();
        if (command.Length == 0 || string.IsNullOrWhiteSpace(command[0]))
        {
            throw new ArgumentException("Supply an executable after --.");
        }

        var start = new ProcessStartInfo(command[0])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in command.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Unable to start child.");
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var registration = lifetime.Token.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                // A concurrent natural exit already released the child.
            }
        });

        async Task<Reduction> Pump(Stream from, Stream to)
        {
            try
            {
                return await OutputSanitizer.FilterAsync(from, to, options, lifetime.Token);
            }
            catch
            {
                await lifetime.CancelAsync();
                throw;
            }
        }

        var stdout = Pump(process.StandardOutput.BaseStream, output);
        var stderr = Pump(process.StandardError.BaseStream, errors);
        await Task.WhenAll(stdout, stderr, process.WaitForExitAsync(lifetime.Token));
        return (process.ExitCode, await stdout + await stderr);
    }
}
