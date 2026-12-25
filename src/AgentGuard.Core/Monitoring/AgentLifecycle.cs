namespace AgentGuard.Core.Monitoring;

public enum AgentState { Idle, AgentActive, ExitingDebounce, Optimizing, Suspended, Error }

public sealed class AgentLifecycle(TimeSpan delay)
{
    public AgentState State { get; private set; }
    private TimeSpan due;

    // Only an observed active -> quiet edge arms a single batch. A blocked edge is discarded.
    public bool Tick(TimeSpan now, bool active, bool safe, bool busy, bool fault = false)
    {
        if (fault) State = AgentState.Error;
        else if (!safe) State = AgentState.Suspended;
        else if (active) State = AgentState.AgentActive;
        else if (State == AgentState.AgentActive)
        {
            due = now + delay;
            State = AgentState.ExitingDebounce;
        }
        else if (State == AgentState.ExitingDebounce)
        {
            if (now >= due && !busy)
            {
                State = AgentState.Optimizing;
                return true;
            }
        }
        else if (State != AgentState.Optimizing || !busy) State = AgentState.Idle;
        return false;
    }
}
