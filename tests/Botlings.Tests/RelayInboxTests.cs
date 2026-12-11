using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>
/// What arrives through the relay: a machine's digest shows its botlings until the next one is due, a replayed or stray
/// digest changes nothing, and a goodbye or a missed deadline takes the machine's botlings offline.
/// </summary>
public sealed class RelayInboxTests
{
    static readonly DateTimeOffset T0 = DateTimeOffset.Now;

    readonly AgentRegistry _registry = new(new BotlingsConfig());

    static AgentSnapshot Agent(string host, string name, AgentState state, string? detail = null) =>
        new($"{host}/{name}", name, host, state, detail, T0, false, false);

    static RelayDigest Digest(DateTimeOffset sent, params AgentSnapshot[] agents) =>
        new("Other Home", sent, sent.AddMinutes(5), false, agents);

    AgentSnapshot? Shown(string name) => _registry.All().SingleOrDefault(a => a.Name == name);

    [Fact]
    public void A_digest_shows_the_other_machines_botlings()
    {
        var inbox = new RelayInbox(_registry);

        Assert.True(inbox.Accept(Digest(T0, Agent("Other Home", "Bea", AgentState.Thinking)), T0));

        var bea = Shown("Bea")!;
        Assert.True(bea.Remote);
        Assert.Equal(AgentState.Thinking, bea.State);
    }

    [Fact]
    public void A_complete_digest_drops_botlings_the_machine_no_longer_has()
    {
        var inbox = new RelayInbox(_registry);
        inbox.Accept(Digest(T0, Agent("Other Home", "Bea", AgentState.Done), Agent("Other Home", "Bea 2", AgentState.Offline)), T0);

        inbox.Accept(Digest(T0.AddMinutes(1), Agent("Other Home", "Bea", AgentState.Done)) with { Complete = true }, T0.AddMinutes(1));

        Assert.NotNull(Shown("Bea"));
        Assert.Null(Shown("Bea 2"));
    }

    [Fact]
    public void A_digest_that_had_to_leave_botlings_out_drops_nothing()
    {
        var inbox = new RelayInbox(_registry);
        inbox.Accept(Digest(T0, Agent("Other Home", "Bea", AgentState.Done), Agent("Other Home", "Cal", AgentState.Done)), T0);

        inbox.Accept(Digest(T0.AddMinutes(1), Agent("Other Home", "Bea", AgentState.Done)), T0.AddMinutes(1));

        Assert.NotNull(Shown("Cal"));
    }

    [Fact]
    public void This_machines_own_digest_coming_back_is_ignored()
    {
        var inbox = new RelayInbox(_registry);
        var own = new RelayDigest(AgentRegistry.Host, T0, T0.AddMinutes(5), false, [Agent(AgentRegistry.Host, "Echo", AgentState.Done)]);

        Assert.False(inbox.Accept(own, T0));
        Assert.Null(Shown("Echo"));
    }

    [Fact]
    public void A_digest_cannot_speak_for_another_machine()
    {
        var inbox = new RelayInbox(_registry);

        inbox.Accept(Digest(T0, Agent("Other Home", "Bea", AgentState.Done), Agent("OTHER", "Mallory", AgentState.Done)), T0);

        Assert.NotNull(Shown("Bea"));
        Assert.Null(Shown("Mallory"));
    }

    [Fact]
    public void A_replayed_or_older_digest_changes_nothing()
    {
        var inbox = new RelayInbox(_registry);
        var older = Digest(T0, Agent("Other Home", "Bea", AgentState.Thinking));
        var newer = Digest(T0.AddMinutes(1), Agent("Other Home", "Bea", AgentState.Done));
        inbox.Accept(newer, T0.AddMinutes(1));

        Assert.False(inbox.Accept(older, T0.AddMinutes(1)));
        Assert.False(inbox.Accept(newer, T0.AddMinutes(1)));
        Assert.Equal(AgentState.Done, Shown("Bea")!.State);
    }

    [Fact]
    public void A_machine_whose_next_digest_is_overdue_goes_offline()
    {
        var inbox = new RelayInbox(_registry);
        inbox.Accept(Digest(T0, Agent("Other Home", "Bea", AgentState.Thinking)), T0);

        inbox.Check(T0.AddMinutes(5) + RelayInbox.Grace - TimeSpan.FromSeconds(1));
        Assert.Equal(AgentState.Thinking, Shown("Bea")!.State);

        inbox.Check(T0.AddMinutes(5) + RelayInbox.Grace + TimeSpan.FromSeconds(1));
        var bea = Shown("Bea")!;
        Assert.Equal(AgentState.Offline, bea.State);
        Assert.Equal("unreachable", bea.Detail);
    }

    [Fact]
    public void The_deadline_counts_from_arrival_so_clocks_need_not_agree()
    {
        var inbox = new RelayInbox(_registry);
        var skewed = Digest(T0.AddHours(-3), Agent("Other Home", "Bea", AgentState.Thinking));

        inbox.Accept(skewed, T0);
        inbox.Check(T0.AddMinutes(4));

        Assert.Equal(AgentState.Thinking, Shown("Bea")!.State);
    }

    [Fact]
    public void A_digest_cannot_put_its_deadline_off_for_long()
    {
        var inbox = new RelayInbox(_registry);
        inbox.Accept(new RelayDigest("Other Home", T0, T0.AddDays(7), false, [Agent("Other Home", "Bea", AgentState.Thinking)]), T0);

        inbox.Check(T0 + RelayInbox.LongestWait + RelayInbox.Grace + TimeSpan.FromSeconds(1));

        Assert.Equal(AgentState.Offline, Shown("Bea")!.State);
    }

    [Fact]
    public void A_goodbye_takes_the_machines_botlings_offline_at_once()
    {
        var inbox = new RelayInbox(_registry);
        inbox.Accept(Digest(T0, Agent("Other Home", "Bea", AgentState.Thinking), Agent("Other Home", "Cy", AgentState.Done)), T0);

        inbox.Accept(new RelayDigest("Other Home", T0.AddSeconds(30), T0.AddSeconds(30), true, []), T0.AddSeconds(30));

        Assert.Equal(AgentState.Offline, Shown("Bea")!.State);
        Assert.Equal(AgentState.Offline, Shown("Cy")!.State);
    }

    [Fact]
    public void A_late_digest_from_before_a_restart_shows_offline_when_its_deadline_has_passed()
    {
        var inbox = new RelayInbox(_registry);

        inbox.Accept(Digest(T0.AddHours(-2), Agent("Other Home", "Bea", AgentState.Thinking)), T0.AddHours(-2));
        inbox.Check(T0);

        Assert.Equal(AgentState.Offline, Shown("Bea")!.State);
    }
}
