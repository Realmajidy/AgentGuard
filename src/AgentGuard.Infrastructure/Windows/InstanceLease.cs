namespace AgentGuard.Infrastructure.Windows;

public static class InstanceLease
{
    public static Mutex? TryAcquire(string name)
    {
        // The lifetime of the handle is the lease. No thread owns the mutex.
        var mutex = new Mutex(false, name, new NamedWaitHandleOptions
        {
            CurrentUserOnly = true,
            CurrentSessionOnly = true
        }, out var createdNew);
        if (createdNew)
        {
            return mutex;
        }

        mutex.Dispose();
        return null;
    }
}
