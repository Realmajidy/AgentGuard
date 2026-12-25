using AgentGuard.Daemon.Hosting;
using AgentGuard.Infrastructure.Ipc;
using AgentGuard.Infrastructure.Filesystem;
using AgentGuard.Infrastructure.Logging;
using AgentGuard.Infrastructure.Storage;
using AgentGuard.Infrastructure.Windows;

try
{
    if (args is ["filter-log", var pipeRoot]) return await OutputHook.Pipe(pipeRoot);
    if (args is ["hook", var client, var directory])
        return await OutputHook.Run(client, directory);
    var portableData = Path.Combine(AppContext.BaseDirectory, "data");
    var data = Environment.GetEnvironmentVariable("AGENTGUARD_DATA_ROOT") ?? portableData;
    if (!AgentGuard.Core.Models.LocalPathPolicy.IsValid(data))
    {
        Console.Error.WriteLine("AGENTGUARD_DATA_ROOT must be an absolute local drive path.");
        return 1;
    }

    AgentGuard.Infrastructure.Filesystem.MaintenanceScope.CheckPath(data);
    if (args.Length != 0)
    {
        if (args is ["hooks", var mode, var project])
        {
            Console.WriteLine(new WorkspaceHooks(data, Environment.ProcessPath!).Manage(project, mode));
            return 0;
        }
        if (TokenCommands.Handles(args[0]))
        {
            return await TokenCommands.RunAsync(args, data);
        }
        try
        {
            return MaintenanceCommands.Run(args, data);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or FormatException or System.ComponentModel.Win32Exception or
            Microsoft.Data.Sqlite.SqliteException or System.Text.Json.JsonException or OperationCanceledException or
            KeyNotFoundException or DllNotFoundException or EntryPointNotFoundException or OverflowException)
        {
            Console.Error.WriteLine($"Maintenance stopped. {ex.Message} Review receipts before retrying.");
            return 1;
        }
    }

    using var instance = InstanceLease.TryAcquire("AgentGuard.Daemon.v6");
    if (instance is null)
    {
        Console.Error.WriteLine("AgentGuard daemon is already running in this session.");
        return 2;
    }

    var clock = TimeProvider.System;
    var logs = Path.Combine(data, "logs", LocalIpc.SessionId.ToString(System.Globalization.CultureInfo.InvariantCulture));
    var host = new DaemonHost(new JsonSettingsStore(data), new RollingLog(logs, clock), clock, data);
    using var stop = new CancellationTokenSource();
    ConsoleCancelEventHandler onCancel = (_, args) =>
    {
        args.Cancel = true;
        stop.Cancel();
    };
    Console.CancelKeyPress += onCancel;
    try
    {
        await host.RunAsync(stop.Token);
        return 0;
    }
    catch (OperationCanceledException) when (stop.IsCancellationRequested)
    {
        return 0;
    }
    finally
    {
        Console.CancelKeyPress -= onCancel;
    }
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or InvalidDataException)
{
    Console.Error.WriteLine($"AgentGuard daemon failed to start or listen ({ex.GetType().Name}).");
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"AgentGuard daemon stopped unexpectedly ({ex.GetType().Name}). {ex.Message}");
    return 1;
}
