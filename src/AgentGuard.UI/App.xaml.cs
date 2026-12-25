using Microsoft.UI.Xaml;
using AgentGuard.Infrastructure.Ipc;
using AgentGuard.Infrastructure.Windows;

namespace AgentGuard.UI;

public partial class App : Application
{
    private MainWindow? mainWindow;
    private EventWaitHandle? show;
    private RegisteredWaitHandle? listener;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + LocalIpc.PipeName + ".Show");
        var instance = InstanceLease.TryAcquire("AgentGuard.UI.v6");
        if (instance is null)
        {
            show.Set();
            show.Dispose();
            Exit();
            return;
        }

        mainWindow = new MainWindow(new DaemonPipeClient(LocalIpc.PipeName));
        var dispatcher = mainWindow.DispatcherQueue;
        listener = ThreadPool.RegisterWaitForSingleObject(show, (_, _) =>
            dispatcher.TryEnqueue(mainWindow.Reveal), null, Timeout.Infinite, false);
        mainWindow.Closed += (_, _) =>
        {
            listener.Unregister(null);
            show.Dispose();
            instance.Dispose();
        };
        mainWindow.Activate();
        mainWindow.StartStatusUpdates();
    }
}
