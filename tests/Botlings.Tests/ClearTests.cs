using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>/clear wipes a session's memory: its botling glitches for a moment and carries on as the fresh session.</summary>
public class ClearTests
{
    const string Webshop = @"C:\Code\Webshop";

    static AgentSnapshot Agent(AgentState state) =>
        new("Desk/Ida", "Ida", "Desk", state, "running tests", DateTimeOffset.Now, false, false, TranscriptPath: "old.jsonl");

    [Fact]
    public void A_cleared_session_glitches_and_waits_instead_of_ending()
    {
        var before = DateTimeOffset.Now;

        var next = HookMapper.Apply(Agent(AgentState.Done), "SessionEnd", null, null, null, reason: "clear")!;

        Assert.Equal(AgentState.Idle, next.State);
        Assert.Null(next.Detail);
        Assert.Equal(HookMapper.Glitch, next.Emote);
        Assert.InRange(next.EmoteUntil!.Value, before + TimeSpan.FromSeconds(1), before + TimeSpan.FromSeconds(3));
        Assert.NotNull(next.ClearedAt);
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("prompt_input_exit")]
    [InlineData(null)]
    public void Any_other_end_is_offline(string? reason)
    {
        var next = HookMapper.Apply(Agent(AgentState.Done), "SessionEnd", null, null, null, reason: reason)!;

        Assert.Equal(AgentState.Offline, next.State);
        Assert.Null(next.Emote);
    }

    [Fact]
    public void The_fresh_session_after_a_clear_keeps_the_botling()
    {
        var r = new AgentRegistry(new BotlingsConfig { Agents = [new("Webshop", "Ida", 115, 1)] });
        r.Update(Webshop, "old.jsonl", a => AgentRegistry.WithTranscript(a, "old.jsonl") with { State = AgentState.Done, LastHook = DateTimeOffset.Now });
        r.UpdateShown("old.jsonl", a => HookMapper.Apply(a, "SessionEnd", null, null, null, reason: "clear")!);

        Assert.NotNull(r.TakeFreeSeat(Webshop, "new.jsonl", a => a with { LastHook = DateTimeOffset.Now }));
        r.Update(Webshop, "new.jsonl", a => AgentRegistry.WithTranscript(a, "new.jsonl") with { State = AgentState.Thinking, LastHook = DateTimeOffset.Now });

        var ida = Assert.Single(r.All());
        Assert.Equal("Ida", ida.Name);
        Assert.Equal("new.jsonl", ida.TranscriptPath);
        Assert.Null(ida.ClearedAt);
    }

    [Fact]
    public void Without_the_start_hook_the_first_prompt_takes_the_cleared_botling_and_keeps_it()
    {
        var r = new AgentRegistry(new BotlingsConfig { Agents = [new("Webshop", "Ida", 115, 1)] });
        r.Update(Webshop, "old.jsonl", a => AgentRegistry.WithTranscript(a, "old.jsonl") with { State = AgentState.Done, LastHook = DateTimeOffset.Now });
        r.UpdateShown("old.jsonl", a => HookMapper.Apply(a, "SessionEnd", null, null, null, reason: "clear")!);

        r.Update(Webshop, "new.jsonl", a => AgentRegistry.WithTranscript(a, "new.jsonl") with { State = AgentState.Thinking, LastHook = DateTimeOffset.Now });
        var third = r.Update(Webshop, "third.jsonl", a => AgentRegistry.WithTranscript(a, "third.jsonl") with { State = AgentState.Thinking, LastHook = DateTimeOffset.Now });

        Assert.Equal("new.jsonl", r.All().Single(a => a.Name == "Ida").TranscriptPath);
        Assert.Equal("Ida 2", third.Name);
    }

    [Fact]
    public void A_botling_cleared_long_ago_waits_its_turn_like_any_free_seat()
    {
        var r = new AgentRegistry(new BotlingsConfig { Agents = [new("Webshop", "Ida", 115, 1)] });
        r.Update(Webshop, "old.jsonl", a => AgentRegistry.WithTranscript(a, "old.jsonl") with { State = AgentState.Done, LastHook = DateTimeOffset.Now });
        r.Update(Webshop, "two.jsonl", a => AgentRegistry.WithTranscript(a, "two.jsonl") with { State = AgentState.Idle, ClearedAt = DateTimeOffset.Now.AddMinutes(-5), LastHook = DateTimeOffset.Now });
        r.UpdateShown("old.jsonl", a => a with { State = AgentState.Offline });

        Assert.Equal("Ida", r.TakeFreeSeat(Webshop, "new.jsonl", a => a)!.Name);
    }

    [Fact]
    public void Other_machines_see_the_glitch_but_not_the_bookkeeping()
    {
        var cleared = HookMapper.Apply(Agent(AgentState.Done), "SessionEnd", null, null, null, reason: "clear")!;

        var sent = PeerInput.Outgoing(cleared);
        var received = PeerInput.Accept(sent with { Host = "Other Laptop" });

        Assert.Null(sent.ClearedAt);
        Assert.Equal(HookMapper.Glitch, received!.Emote);
    }
}
