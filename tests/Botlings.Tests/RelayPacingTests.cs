using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>
/// A relay digest goes out when something visible changes, at most once a minute; a call for the user goes out at once;
/// otherwise a keep-alive every five minutes, or every fifteen while every agent sleeps.
/// </summary>
public sealed class RelayPacingTests
{
    static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    static AgentSnapshot Agent(string name, AgentState state, string? detail = null) =>
        new($"PC/{name}", name, "PC", state, detail, T0, false, false);

    [Fact]
    public void The_first_digest_goes_out_at_once()
    {
        Assert.True(new RelayPacing().Due(T0, [Agent("Ida", AgentState.Thinking)]));
    }

    [Fact]
    public void A_change_waits_until_a_minute_after_the_last_digest()
    {
        var pacing = new RelayPacing();
        pacing.Sent(T0, [Agent("Ida", AgentState.Thinking)]);
        List<AgentSnapshot> changed = [Agent("Ida", AgentState.Done)];

        Assert.False(pacing.Due(T0.AddSeconds(20), changed));
        Assert.True(pacing.Due(T0.AddSeconds(60), changed));
    }

    [Fact]
    public void A_call_for_the_user_goes_out_at_once()
    {
        var pacing = new RelayPacing();
        pacing.Sent(T0, [Agent("Ida", AgentState.Thinking), Agent("Lena", AgentState.Done)]);

        Assert.True(pacing.Due(T0.AddSeconds(5), [Agent("Ida", AgentState.NeedsYou), Agent("Lena", AgentState.Done)]));
    }

    [Fact]
    public void A_call_already_sent_does_not_skip_the_wait_for_other_changes()
    {
        var pacing = new RelayPacing();
        pacing.Sent(T0, [Agent("Ida", AgentState.NeedsYou), Agent("Lena", AgentState.Thinking)]);

        Assert.False(pacing.Due(T0.AddSeconds(5), [Agent("Ida", AgentState.NeedsYou), Agent("Lena", AgentState.Done)]));
    }

    [Fact]
    public void A_new_detail_on_a_call_goes_out_at_once()
    {
        var pacing = new RelayPacing();
        pacing.Sent(T0, [Agent("Ida", AgentState.NeedsYou, "question")]);

        Assert.True(pacing.Due(T0.AddSeconds(5), [Agent("Ida", AgentState.NeedsYou, "Allow Bash?")]));
    }

    [Fact]
    public void Nothing_changing_sends_a_keep_alive_every_five_minutes()
    {
        var pacing = new RelayPacing();
        List<AgentSnapshot> same = [Agent("Ida", AgentState.Thinking)];
        pacing.Sent(T0, same);

        Assert.False(pacing.Due(T0.AddMinutes(4), same));
        Assert.True(pacing.Due(T0.AddMinutes(5), same));
        Assert.Equal(T0.AddMinutes(5), pacing.NextBy(T0, same));
    }

    [Fact]
    public void While_every_agent_rests_the_keep_alive_slows_to_fifteen_minutes()
    {
        var pacing = new RelayPacing();
        List<AgentSnapshot> resting = [Agent("Ida", AgentState.Sleeping), Agent("Lena", AgentState.Idle), Agent("Rita", AgentState.Offline)];
        pacing.Sent(T0, resting);

        Assert.False(pacing.Due(T0.AddMinutes(14), resting));
        Assert.True(pacing.Due(T0.AddMinutes(15), resting));
        Assert.Equal(T0.AddMinutes(15), pacing.NextBy(T0, resting));
        Assert.Equal(T0.AddMinutes(15), pacing.NextBy(T0, []));
    }

    [Fact]
    public void After_a_goodbye_or_a_wake_the_next_digest_goes_out_at_once()
    {
        var pacing = new RelayPacing();
        List<AgentSnapshot> same = [Agent("Ida", AgentState.Thinking)];
        pacing.Sent(T0, same);

        pacing.Reset();

        Assert.True(pacing.Due(T0.AddSeconds(1), same));
    }

    [Fact]
    public void An_emote_that_ended_is_no_change()
    {
        var ended = Agent("Ida", AgentState.Done) with { Emote = "happy", EmoteUntil = T0.AddSeconds(3) };

        var visible = RelayPacing.Visible([ended], T0.AddSeconds(10));

        Assert.Equal(Agent("Ida", AgentState.Done), Assert.Single(visible));
    }

    [Fact]
    public void Local_bookkeeping_is_left_out_and_the_order_is_stable()
    {
        var a = Agent("Rita", AgentState.Done) with { LastHook = T0, TranscriptPath = "C:/x.jsonl" };
        var b = Agent("Ida", AgentState.Done);

        var visible = RelayPacing.Visible([a, b], T0);

        Assert.Equal(["Ida", "Rita"], visible.Select(v => v.Name));
        Assert.All(visible, v => Assert.Null(v.LastHook));
        Assert.All(visible, v => Assert.Null(v.TranscriptPath));
    }
}
