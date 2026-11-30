using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

/// <summary>The settings window edits a draft; Save checks it and writes it to the config, saying whether the network changed.</summary>
public sealed class SettingsDraftTests
{
    [Fact]
    public void A_draft_starts_as_the_config_is()
    {
        var config = new BotlingsConfig
        {
            Layout = BotlingLayout.Vertical, Scale = 1.3, Outfit = "santa", Token = "key-key-key-key-key", Peers = ["http://mac.local:7777"],
            Relay = new RelaySettings { Server = "https://ntfy.example", Topic = "botlings-1", AccessToken = "tk_x" },
        };

        var draft = SettingsDraft.From(config);

        Assert.Equal(BotlingLayout.Vertical, draft.Layout);
        Assert.Equal(1.3, draft.Scale);
        Assert.Equal("santa", draft.Outfit);
        Assert.True(draft.LocalNetwork);
        Assert.Equal(["http://mac.local:7777"], draft.Peers);
        Assert.True(draft.Relay);
        Assert.Equal("https://ntfy.example", draft.Server);
        Assert.Equal("botlings-1", draft.Topic);
        Assert.Equal("tk_x", draft.AccessToken);
        Assert.Equal("key-key-key-key-key", draft.Key);
    }

    [Fact]
    public void A_fresh_config_has_no_network_and_the_public_relay_server_ready()
    {
        var draft = SettingsDraft.From(new BotlingsConfig());

        Assert.False(draft.LocalNetwork);
        Assert.False(draft.Relay);
        Assert.Equal("https://ntfy.sh", draft.Server);
        Assert.Equal("", draft.Key);
    }

    [Fact]
    public void Switching_a_network_on_creates_the_key_and_topic_it_needs()
    {
        var draft = SettingsDraft.From(new BotlingsConfig());

        draft.Relay = true;
        draft.EnsureReady();

        Assert.True(draft.Key.Length >= 40);
        Assert.Matches("^botlings-[0-9a-f]{24}$", draft.Topic);
    }

    [Fact]
    public void A_key_and_topic_already_there_are_kept()
    {
        var draft = SettingsDraft.From(new BotlingsConfig { Token = "pasted-key-from-the-mac" });
        draft.Topic = "botlings-shared";

        draft.Relay = true;
        draft.EnsureReady();

        Assert.Equal("pasted-key-from-the-mac", draft.Key);
        Assert.Equal("botlings-shared", draft.Topic);
    }

    [Theory]
    [InlineData("http://mac.local:7777", true)]
    [InlineData("http://192.168.1.20:7777/", true)]
    [InlineData("mac.local:7777", false)]
    [InlineData("ftp://mac.local", false)]
    [InlineData("http://mac.local:7777/peer?x=1", false)]
    public void A_peer_is_the_base_address_of_another_botlings(string peer, bool fine)
    {
        var draft = SettingsDraft.From(new BotlingsConfig());
        draft.LocalNetwork = true;
        draft.Peers.Add(peer);
        draft.EnsureReady();

        Assert.Equal(fine, draft.Problems().Count == 0);
    }

    [Theory]
    [InlineData("https://ntfy.sh", "botlings-1", "", true)]
    [InlineData("ntfy.sh", "botlings-1", "", false)]
    [InlineData("https://ntfy.sh", "has space", "", false)]
    [InlineData("https://ntfy.sh", "botlings-1", "short", false)]
    public void The_relay_and_key_are_checked_before_saving(string server, string topic, string key, bool fine)
    {
        var draft = SettingsDraft.From(new BotlingsConfig { Token = key });
        draft.Relay = true;
        draft.Server = server;
        draft.Topic = topic;
        draft.EnsureReady();

        Assert.Equal(fine, draft.Problems().Count == 0);
    }

    [Fact]
    public void Problems_are_not_checked_for_a_network_that_is_off()
    {
        var draft = SettingsDraft.From(new BotlingsConfig());
        draft.Server = "nonsense";
        draft.Peers.Add("nonsense");

        Assert.Empty(draft.Problems());
    }

    [Fact]
    public void Saving_writes_the_network_and_says_it_changed()
    {
        var config = new BotlingsConfig();
        var draft = SettingsDraft.From(config);
        draft.Relay = true;
        draft.AccessToken = "tk_abc";
        draft.EnsureReady();

        Assert.True(draft.ApplyTo(config));

        Assert.False(config.LocalNetworkOn);
        Assert.Equal(draft.Key, config.Token);
        Assert.Equal(new { Enabled = true, Server = "https://ntfy.sh", draft.Topic, AccessToken = (string?)"tk_abc" },
            new { config.Relay!.Enabled, config.Relay.Server, config.Relay.Topic, config.Relay.AccessToken });
    }

    [Fact]
    public void Saving_without_network_changes_says_so()
    {
        var config = new BotlingsConfig { Token = "key-key-key-key-key", LocalNetwork = true };
        var draft = SettingsDraft.From(config);
        draft.Layout = BotlingLayout.Vertical;

        Assert.False(draft.ApplyTo(config));
    }

    [Fact]
    public void Switching_the_relay_off_keeps_its_settings_for_later()
    {
        var config = new BotlingsConfig { Token = "key-key-key-key-key", Relay = new RelaySettings { Topic = "botlings-1", AccessToken = "tk" } };
        var draft = SettingsDraft.From(config);

        draft.Relay = false;

        Assert.True(draft.ApplyTo(config));
        Assert.False(config.Relay!.Enabled);
        Assert.Equal("botlings-1", config.Relay.Topic);
        Assert.Equal("tk", config.Relay.AccessToken);
    }

    [Fact]
    public void Switching_the_local_network_off_is_saved_as_off_even_with_a_key()
    {
        var config = new BotlingsConfig { Token = "key-key-key-key-key" };
        var draft = SettingsDraft.From(config);

        draft.LocalNetwork = false;

        Assert.True(draft.ApplyTo(config));
        Assert.False(config.LocalNetworkOn);
        Assert.Equal("key-key-key-key-key", config.Token);
    }
}
