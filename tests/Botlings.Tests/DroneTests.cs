using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>Every subagent a session runs is a drone around its botling, from its launch until it finishes.</summary>
public class DroneTests
{
    static readonly DateTimeOffset T0 = new(2026, 12, 2, 10, 0, 0, TimeSpan.FromHours(1));

    static AgentSnapshot Agent(AgentState state = AgentState.Done) =>
        new("Desk/Lena", "Lena", "Desk", state, null, T0, false, false);

    [Fact]
    public void A_launched_subagent_is_a_drone_until_it_stops()
    {
        var one = HookMapper.Track(Agent(), "SubagentStart", "a1", T0);
        var two = HookMapper.Track(one, "SubagentStart", "a2", T0);
        var back = HookMapper.Track(two, "SubagentStop", "a1", T0.AddMinutes(1));

        Assert.Equal(1, one.Drones);
        Assert.Equal(2, two.Drones);
        Assert.Equal(1, back.Drones);
        Assert.Equal(["a2"], back.Subagents!.Keys);
    }

    [Fact]
    public void A_subagent_seen_only_through_its_tool_calls_is_a_drone_too()
    {
        var next = HookMapper.Track(Agent(), "PreToolUse", "a1", T0);

        Assert.Equal(1, next.Drones);
    }

    [Fact]
    public void The_sessions_own_hooks_leave_the_drones_alone()
    {
        var flying = HookMapper.Track(Agent(), "SubagentStart", "a1", T0);

        Assert.Same(flying, HookMapper.Track(flying, "Stop", null, T0.AddMinutes(1)));
    }

    [Fact]
    public void An_ended_session_takes_its_drones_home()
    {
        var flying = HookMapper.Track(HookMapper.Track(Agent(), "SubagentStart", "a1", T0), "SubagentStart", "a2", T0);

        var ended = HookMapper.Track(flying, "SessionEnd", null, T0.AddMinutes(1));

        Assert.Equal(0, ended.Drones);
        Assert.Null(ended.Subagents);
    }

    [Fact]
    public void A_subagent_that_went_quiet_long_ago_docks()
    {
        var registry = new AgentRegistry(new BotlingsConfig());
        registry.Update(@"C:\Code\Webshop2", "e8cd1714.jsonl", a => HookMapper.Track(a, "SubagentStart", "old", T0) with { TranscriptPath = "e8cd1714.jsonl" });
        registry.Update(@"C:\Code\Webshop2", "e8cd1714.jsonl", a => HookMapper.Track(a, "PreToolUse", "fresh", T0 + AgentRegistry.SilenceLimit));

        registry.CheckSilence(T0 + AgentRegistry.SilenceLimit + TimeSpan.FromSeconds(1));

        Assert.Equal(["fresh"], registry.All().Single().Subagents!.Keys);
        Assert.Equal(1, registry.All().Single().Drones);
    }

    [Fact]
    public void Other_machines_see_how_many_drones_but_not_which()
    {
        var flying = HookMapper.Track(Agent(), "SubagentStart", "a1", T0);

        var sent = PeerInput.Outgoing(flying);

        Assert.Null(sent.Subagents);
        Assert.Equal(1, sent.Drones);
    }
}
