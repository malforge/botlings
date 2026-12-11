using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>The strip keeps every botling it has seen across restarts, until told to forget the offline ones.</summary>
public class RememberTests : IDisposable
{
    readonly string _state = Path.Combine(Path.GetTempPath(), $"botlings-state-{Guid.NewGuid():N}.json");
    static BotlingsConfig Config() => new() { Agents = [new("Webshop", "Ida")] };

    static AgentSnapshot Hazel(AgentState state = AgentState.Thinking, string? url = null) =>
        new("Other Mac/Hazel", "Hazel", "Other Mac", state, "busy", DateTimeOffset.Now, true, true, Hue: 185, Number: 4, SessionUrl: url);

    public void Dispose() => File.Delete(_state);

    [Fact]
    public void A_peer_head_survives_a_restart_as_offline()
    {
        var before = new AgentRegistry(Config(), _state);
        before.ApplyRemote(Hazel());
        before.SaveNow();

        var hazel = new AgentRegistry(Config(), _state).All().Single(a => a.Name == "Hazel");

        Assert.Equal(AgentState.Offline, hazel.State);
        Assert.True(hazel.Remote);
        Assert.Equal(4, hazel.Number);
        Assert.Null(hazel.Detail);
    }

    [Fact]
    public void A_remembered_peer_head_keeps_only_a_valid_session_url()
    {
        var before = new AgentRegistry(Config(), _state);
        before.ApplyRemote(Hazel(url: "https://claude.ai/new?q=x"));
        before.SaveNow();

        Assert.Null(new AgentRegistry(Config(), _state).All().Single(a => a.Name == "Hazel").SessionUrl);
    }

    [Fact]
    public void Forgetting_removes_only_offline_heads()
    {
        var registry = new AgentRegistry(Config());
        registry.ApplyRemote(Hazel(AgentState.Offline));
        registry.ApplyRemote(Hazel() with { Key = "Other Mac/Delia", Name = "Delia" });
        var removed = new List<string>();
        registry.Removed += removed.Add;

        registry.ForgetOffline();

        Assert.Equal(["Delia"], registry.All().Select(a => a.Name));
        Assert.Equal(2, removed.Count);
    }

    [Fact]
    public void A_forgotten_head_comes_back_when_heard_from()
    {
        var registry = new AgentRegistry(Config());
        registry.ApplyRemote(Hazel(AgentState.Offline));
        registry.ForgetOffline();

        registry.ApplyRemote(Hazel());

        Assert.Contains(registry.All(), a => a.Name == "Hazel");
    }
}
