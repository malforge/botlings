using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

public class AgentActivityTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    static readonly TimeSpan Window = TimeSpan.FromMinutes(30);

    static AgentSnapshot Agent(AgentState state, TimeSpan ago, bool silent = false, int drones = 0) =>
        new("host/Ida", "Ida", "host", state, null, Now - ago, false, false, LastHook: Now - ago, Silent: silent, Drones: drones);

    static bool Active(AgentSnapshot agent) => AgentActivity.IsActive(agent, Now, Window);

    [Fact]
    public void Offline_is_never_active() => Assert.False(Active(Agent(AgentState.Offline, TimeSpan.Zero)));

    [Fact]
    public void Sleeping_is_never_active() => Assert.False(Active(Agent(AgentState.Sleeping, TimeSpan.Zero)));

    [Fact]
    public void Waiting_on_the_user_is_active_however_long_ago() => Assert.True(Active(Agent(AgentState.NeedsYou, TimeSpan.FromDays(2))));

    [Theory]
    [InlineData(AgentState.WaitingAgent)]
    [InlineData(AgentState.WaitingTask)]
    public void Waiting_on_a_subagent_or_task_is_active_however_long_ago(AgentState state) => Assert.True(Active(Agent(state, TimeSpan.FromHours(2))));

    [Fact]
    public void Waiting_on_a_pr_past_the_window_is_not_active() => Assert.False(Active(Agent(AgentState.WaitingPr, TimeSpan.FromHours(2))));

    [Fact]
    public void Thinking_is_active_however_long_ago() => Assert.True(Active(Agent(AgentState.Thinking, TimeSpan.FromHours(3))));

    [Fact]
    public void Silent_thinking_past_the_window_is_not_active() => Assert.False(Active(Agent(AgentState.Thinking, TimeSpan.FromHours(3), silent: true)));

    [Fact]
    public void Done_within_the_window_is_active() => Assert.True(Active(Agent(AgentState.Done, TimeSpan.FromMinutes(10))));

    [Fact]
    public void Done_past_the_window_is_not_active() => Assert.False(Active(Agent(AgentState.Done, TimeSpan.FromMinutes(31))));

    [Fact]
    public void Idle_past_the_window_with_subagents_running_is_active() => Assert.True(Active(Agent(AgentState.Idle, TimeSpan.FromHours(1), drones: 1)));

    [Fact]
    public void A_later_hook_than_the_state_change_counts()
    {
        var agent = Agent(AgentState.Done, TimeSpan.FromHours(2)) with { LastHook = Now - TimeSpan.FromMinutes(5) };
        Assert.True(Active(agent));
    }

    [Fact]
    public void Config_window_defaults_and_follows_minutes()
    {
        Assert.Equal(AgentActivity.DefaultWindow, new BotlingsConfig().ActiveWindow);
        Assert.Equal(TimeSpan.FromMinutes(90), new BotlingsConfig { ActiveMinutes = 90 }.ActiveWindow);
        Assert.Equal(AgentActivity.DefaultWindow, new BotlingsConfig { ActiveMinutes = 0 }.ActiveWindow);
        Assert.Equal(BotlingsConfig.LongestActiveWindow, new BotlingsConfig { ActiveMinutes = 1e20 }.ActiveWindow);
    }
}
