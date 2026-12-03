using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>
/// A session that starts is ready to talk to, so it wakes a botling its folder already has. It never adds one: a run that
/// opens and closes without a prompt would otherwise leave a botling behind.
/// </summary>
public class SessionStartTests
{
    const string Webshop = @"C:\Code\Webshop";

    static AgentRegistry Ida() => new(new BotlingsConfig { Agents = [new("Webshop", "Ida", 115, 1)] });

    static AgentSnapshot? Start(AgentRegistry r, string transcript, string cwd = Webshop) =>
        r.TakeFreeSeat(cwd, transcript, a => HookMapper.Apply(AgentRegistry.WithTranscript(a, transcript), "SessionStart", null, null, null)! with { LastHook = DateTimeOffset.Now });

    static AgentSnapshot Prompt(AgentRegistry r, string transcript) =>
        r.Update(Webshop, transcript, a => AgentRegistry.WithTranscript(a, transcript) with { State = AgentState.Thinking, LastHook = DateTimeOffset.Now });

    [Fact]
    public void A_started_session_wakes_its_folders_offline_botling()
    {
        var r = Ida();

        var ida = Start(r, "a.jsonl");

        Assert.Equal("Ida", ida!.Name);
        Assert.Equal(AgentState.Idle, ida.State);
        Assert.Equal("a.jsonl", ida.TranscriptPath);
    }

    [Fact]
    public void Its_first_prompt_stays_on_the_botling_it_woke()
    {
        var r = Ida();
        Start(r, "a.jsonl");

        Prompt(r, "a.jsonl");

        Assert.Equal(AgentState.Thinking, Assert.Single(r.All()).State);
    }

    [Fact]
    public void A_start_never_adds_a_botling()
    {
        var r = Ida();
        Prompt(r, "a.jsonl");

        Assert.Null(Start(r, "b.jsonl"));
        Assert.Null(Start(r, "c.jsonl", @"C:\Code\Wiki"));
        Assert.Single(r.All());
        Assert.Equal("a.jsonl", r.All().Single().TranscriptPath);
    }

    [Fact]
    public void A_start_leaves_a_quiet_session_its_botling()
    {
        var r = Ida();
        r.Update(Webshop, "a.jsonl", a => AgentRegistry.WithTranscript(a, "a.jsonl") with { State = AgentState.Done, LastHook = DateTimeOffset.Now.AddHours(-2) });

        Assert.Null(Start(r, "b.jsonl"));
        Assert.Equal("a.jsonl", r.All().Single().TranscriptPath);
    }

    [Fact]
    public void A_start_takes_the_first_free_seat()
    {
        var r = Ida();
        Prompt(r, "a.jsonl");
        Prompt(r, "b.jsonl");
        r.UpdateShown("b.jsonl", a => HookMapper.Apply(a, "SessionEnd", null, null, null)!);
        r.UpdateShown("a.jsonl", a => HookMapper.Apply(a, "SessionEnd", null, null, null)!);

        Assert.Equal("Ida", Start(r, "c.jsonl")!.Name);
        Assert.Equal("Ida 2", Start(r, "d.jsonl")!.Name);
    }

    [Fact]
    public void A_botling_cleared_moments_ago_goes_to_the_fresh_session_first()
    {
        var r = Ida();
        Prompt(r, "a.jsonl");
        Prompt(r, "b.jsonl");
        r.UpdateShown("a.jsonl", a => HookMapper.Apply(a, "SessionEnd", null, null, null)!);
        r.UpdateShown("b.jsonl", a => HookMapper.Apply(a, "SessionEnd", null, null, null, reason: "clear")!);

        Assert.Equal("Ida 2", Start(r, "c.jsonl")!.Name);
    }
}
