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

    [Fact]
    public void A_peer_that_pushes_is_pushed_back_to_at_its_address()
    {
        using var sync = Create();

        sync.Receive([Agent("Mac")], IPAddress.Parse("192.0.2.65"), 7777);

        Assert.Equal(["http://192.0.2.65:7777"], sync.Targets);
    }

    [Fact]
    public void A_peer_that_moves_is_followed_to_its_new_address()
    {
        using var sync = Create();
        sync.Receive([Agent("Mac")], IPAddress.Parse("192.0.2.65"), 7777);

        sync.Receive([Agent("Mac")], IPAddress.Parse("192.0.2.80"), 7777);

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
