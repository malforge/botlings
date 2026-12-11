using System.Net;
using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

public class PeerSyncTests
{
    static AgentSnapshot Agent(string host) =>
        new($"{host}/Hazel", "Hazel", host, AgentState.Done, null, DateTimeOffset.Now, false, true);

    static PeerSync Create(params string[] peers)
    {
        var config = new BotlingsConfig { Token = "t", Peers = [.. peers] };
        return new PeerSync(config, new AgentRegistry(config));
    }

    static (PeerSync Sync, AgentRegistry Registry) CreateWithRegistry()
    {
        var config = new BotlingsConfig { Token = "t" };
        var registry = new AgentRegistry(config);
        return (new PeerSync(config, registry), registry);
    }

    static AgentSnapshot Named(string host, string name) =>
        new($"{host}/{name}", name, host, AgentState.Done, null, DateTimeOffset.Now, false, true);

    [Fact]
    public void A_complete_list_drops_that_machines_botlings_it_no_longer_has()
    {
        var (sync, registry) = CreateWithRegistry();
        using var _ = sync;
        var removed = new List<string>();
        registry.Removed += removed.Add;
        sync.Receive([Named("Other Mac", "Hazel"), Named("Other Mac", "Delia"), Named("Other Mac", "Delia 2"), Named("Other Pi", "Rita")]);

        sync.Receive([Named("Other Mac", "Hazel"), Named("Other Mac", "Delia")], completeFrom: "Other Mac");

        Assert.Equal(["Other Mac/Delia", "Other Mac/Hazel", "Other Pi/Rita"], registry.All().Select(a => a.Key).Order());
        Assert.Equal(["Other Mac/Delia 2"], removed);
    }

    [Fact]
    public void A_single_change_or_an_older_peers_push_drops_nothing()
    {
        var (sync, registry) = CreateWithRegistry();
        using var _ = sync;
        sync.Receive([Named("Other Mac", "Hazel"), Named("Other Mac", "Delia")]);

        sync.Receive([Named("Other Mac", "Hazel")]);

        Assert.Equal(2, registry.All().Count);
    }

    [Fact]
    public void A_complete_list_can_say_nothing_is_left()
    {
        var (sync, registry) = CreateWithRegistry();
        using var _ = sync;
        sync.Receive([Named("Other Mac", "Hazel")]);

        sync.Receive([], completeFrom: "Other Mac");

        Assert.Empty(registry.All());
    }

    [Fact]
    public void A_complete_list_never_drops_this_machines_own_botlings()
    {
        var (sync, registry) = CreateWithRegistry();
        using var _ = sync;
        registry.Update(@"C:\Code\Webshop", "a.jsonl", a => a with { State = AgentState.Done, TranscriptPath = "a.jsonl" });

        sync.Receive([], completeFrom: AgentRegistry.Host);

        Assert.Single(registry.All());
    }

    [Fact]
    public void A_peer_that_pushes_is_pushed_back_to_at_its_address()
    {
        using var sync = Create();

        sync.Receive([Agent("Other Mac")], IPAddress.Parse("192.0.2.65"), 7777);

        Assert.Equal(["http://192.0.2.65:7777"], sync.Targets);
    }

    [Fact]
    public void A_peer_that_moves_is_followed_to_its_new_address()
    {
        using var sync = Create();
        sync.Receive([Agent("Other Mac")], IPAddress.Parse("192.0.2.65"), 7777);

        sync.Receive([Agent("Other Mac")], IPAddress.Parse("192.0.2.80"), 7777);

        Assert.Equal(["http://192.0.2.80:7777"], sync.Targets);
    }

    [Fact]
    public void A_learned_peer_already_configured_is_pushed_to_once()
    {
        using var sync = Create("http://192.0.2.110:7777/");

        sync.Receive([Agent("Desk")], IPAddress.Parse("::ffff:192.0.2.110"), 7777);

        Assert.Equal(["http://192.0.2.110:7777"], sync.Targets);
    }
}
