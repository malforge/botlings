namespace Botlings.Model;

/// <summary>Decides which botlings count as active, for a strip that shows only those.</summary>
public static class AgentActivity
{
    /// <summary>How long a botling stays active after its session was last heard from, unless the config says otherwise.</summary>
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Returns true if <paramref name="agent"/> is working, waiting on the user, a subagent or a task, running subagents,
    /// or was heard from within <paramref name="window"/> of <paramref name="now"/>. Offline and sleeping agents are never active.
    /// </summary>
    /// <remarks>A peer's agent carries no last hook, so for it only the time of its last state change counts.</remarks>
    public static bool IsActive(AgentSnapshot agent, DateTimeOffset now, TimeSpan window) =>
        agent.State switch
        {
            AgentState.Offline or AgentState.Sleeping => false,
            AgentState.NeedsYou or AgentState.WaitingAgent or AgentState.WaitingTask => true,
            AgentState.Thinking when !agent.Silent => true,
            _ => agent.Drones > 0 || now - LastHeard(agent) <= window,
        };

    static DateTimeOffset LastHeard(AgentSnapshot agent) =>
        agent.LastHook is { } hook && hook > agent.Since ? hook : agent.Since;
}
