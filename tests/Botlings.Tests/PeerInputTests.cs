using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>A peer may only change how its own botlings look; nothing it sends may make this machine act.</summary>
public class PeerInputTests
{
    const string Session = "https://claude.ai/code/session_01HQvUiLYErXyadazXGDmUFa";

    static AgentSnapshot Remote(string host = "Other Mac", string name = "Hazel") =>
        new($"{host}/{name}", name, host, AgentState.Done, null, DateTimeOffset.Now, false, true);

    [Theory]
    [InlineData("https://claude.ai/new?q=delete%20everything")]
    [InlineData("https://claude.ai/code/session_01ABC/../../new?q=x")]
    [InlineData("https://claude.ai/code/session_01ABC?q=x")]
    [InlineData("https://evil.example/code/session_01ABC")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("x")]
    public void Anything_but_a_plain_session_url_is_dropped(string url)
    {
        var accepted = PeerInput.Accept(Remote() with { SessionUrl = url });

        Assert.Null(accepted!.SessionUrl);
    }

    [Fact]
    public void A_plain_session_url_is_kept()
    {
        Assert.Equal(Session, PeerInput.Accept(Remote() with { SessionUrl = Session })!.SessionUrl);
    }

    [Fact]
    public void A_forged_key_cannot_overwrite_a_local_agent()
    {
        var registry = new AgentRegistry(new BotlingsConfig { Agents = [new("Webshop", "Ida")] });
        var ida = registry.All().Single(a => a.Name == "Ida");

        registry.ApplyRemote(PeerInput.Accept(Remote() with { Key = ida.Key, State = AgentState.NeedsYou })!);

        Assert.Equal(ida, registry.All().Single(a => a.Key == ida.Key));
    }

    [Fact]
    public void Paths_and_local_bookkeeping_are_dropped()
    {
        var accepted = PeerInput.Accept(Remote() with { TranscriptPath = @"C:\secret.jsonl", LastHook = DateTimeOffset.Now, Asleep = true })!;

        Assert.Null(accepted.TranscriptPath);
        Assert.Null(accepted.LastHook);
        Assert.True(accepted.Remote);
    }

    [Fact]
    public void Out_of_range_values_are_clamped_or_dropped()
    {
        var accepted = PeerInput.Accept(Remote() with
        {
            Detail = new string('x', 5000), Emote = "rm -rf", EmoteUntil = DateTimeOffset.Now.AddDays(1), Hue = 9000, Number = -4,
        })!;

        Assert.True(accepted.Detail!.Length <= PeerInput.MaxText);
        Assert.Null(accepted.Emote);
        Assert.Null(accepted.Hue);
        Assert.Null(accepted.Number);
    }

    [Fact]
    public void An_emote_lasts_no_longer_than_an_agent_could_ask_for()
    {
        var accepted = PeerInput.Accept(Remote() with { Emote = "happy", EmoteUntil = DateTimeOffset.Now.AddDays(1) })!;

        Assert.True(accepted.EmoteUntil <= DateTimeOffset.Now.AddSeconds(31));
    }

    [Theory]
    [InlineData("", "Hazel")]
    [InlineData("Other Mac", "")]
    public void A_snapshot_without_host_or_name_is_rejected(string host, string name)
    {
        Assert.Null(PeerInput.Accept(Remote(host, name)));
    }

    [Fact]
    public void An_undefined_state_is_rejected()
    {
        Assert.Null(PeerInput.Accept(Remote() with { State = (AgentState)42 }));
    }

    [Fact]
    public void Outgoing_snapshots_carry_no_local_paths()
    {
        var local = Remote() with { Remote = false, TranscriptPath = @"C:\Users\x\t.jsonl" };

        Assert.Null(PeerInput.Outgoing(local).TranscriptPath);
    }

    [Fact]
    public void A_click_refuses_anything_but_a_session_url()
    {
        Assert.True(SessionUrl.IsValid(Session));
        Assert.False(SessionUrl.IsValid("https://claude.ai/new?q=x"));
        Assert.False(SessionUrl.IsValid(null));
    }

    [Fact]
    public void Register_session_refuses_other_claude_routes()
    {
        var registry = new AgentRegistry(new BotlingsConfig { Agents = [new("Webshop", "Ida")] });
        new BotlingsTools(registry).RegisterSession(@"C:\Code\Webshop", "https://claude.ai/code/session_01ABC/../../new?q=x");

        Assert.Null(registry.All().Single(a => a.Name == "Ida").SessionUrl);
    }
}
