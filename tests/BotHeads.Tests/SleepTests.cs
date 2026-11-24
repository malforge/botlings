using BotHeads.Model;
using BotHeads.Server;
using Xunit;

namespace BotHeads.Tests;

public class SleepTests
{
    const string Cwd = @"C:\Code\Webshop";

    static (BotHeadsTools Tools, AgentRegistry Registry) Create()
    {
        var registry = new AgentRegistry(new BotHeadsConfig { Agents = [new("Webshop", "Ida")] });
        return (new BotHeadsTools(registry), registry);
    }

    static AgentSnapshot Ida(AgentRegistry r) => r.All().Single(a => a.Name == "Ida");

    static void Hook(AgentRegistry r, string hook, DateTimeOffset at, string? tool = null) =>
        r.Update(Cwd, a => (HookMapper.Apply(a, hook, tool, null, null) ?? a) with { LastHook = at });

    [Fact]
    public void Agent_can_put_itself_to_sleep_and_a_stop_keeps_it_there()
    {
        var (tools, r) = Create();
        tools.SetState(Cwd, "sleeping");
        Hook(r, "Stop", DateTimeOffset.Now);

        Assert.Equal(AgentState.Sleeping, Ida(r).State);
        Assert.True(Ida(r).Asleep);
    }

    [Fact]
    public void Activity_shows_through_then_dozes_off_again()
    {
        var (tools, r) = Create();
        tools.SetState(Cwd, "sleeping");
        var woke = DateTimeOffset.Now;
        Hook(r, "UserPromptSubmit", woke);
        Assert.Equal(AgentState.Thinking, Ida(r).State);

        Hook(r, "Stop", woke);
        r.CheckSleep(woke + TimeSpan.FromSeconds(30));
        Assert.Equal(AgentState.Done, Ida(r).State);

        r.CheckSleep(woke + AgentRegistry.BackToSleep);
        Assert.Equal(AgentState.Sleeping, Ida(r).State);
    }

    [Fact]
    public void Declaring_any_other_state_wakes_it_for_good()
    {
        var (tools, r) = Create();
        tools.SetState(Cwd, "sleeping");
        tools.SetState(Cwd, "done");

        r.CheckSleep(DateTimeOffset.Now + TimeSpan.FromHours(1));

        Assert.Equal(AgentState.Done, Ida(r).State);
        Assert.False(Ida(r).Asleep);
    }

    [Fact]
    public void A_question_waiting_on_the_user_is_not_put_back_to_sleep()
    {
        var (tools, r) = Create();
        tools.SetState(Cwd, "sleeping");
        var at = DateTimeOffset.Now;
        Hook(r, "PreToolUse", at, "AskUserQuestion");

        r.CheckSleep(at + TimeSpan.FromHours(1));

        Assert.Equal(AgentState.NeedsYou, Ida(r).State);
    }

    [Fact]
    public void Hooks_alone_never_put_an_agent_to_sleep()
    {
        var (_, r) = Create();
        var at = DateTimeOffset.Now;
        Hook(r, "UserPromptSubmit", at);
        Hook(r, "Stop", at);

        r.CheckSleep(at + TimeSpan.FromHours(1));

        Assert.Equal(AgentState.Done, Ida(r).State);
    }
}
