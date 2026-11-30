using System.Text.Json;
using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

public class ConfigTests
{
    [Fact]
    public void Saved_config_holds_the_agents_once()
    {
        var json = JsonSerializer.Serialize(new BotlingsConfig { Agents = [new("Webshop", "Ida")] });

        Assert.DoesNotContain("Mappings", json);
    }

    [Fact]
    public void The_layout_is_saved_by_name_and_read_back()
    {
        var json = JsonSerializer.Serialize(new BotlingsConfig { Layout = BotlingLayout.Vertical });

        Assert.Contains("\"Vertical\"", json);
        Assert.Equal(BotlingLayout.Vertical, JsonSerializer.Deserialize<BotlingsConfig>(json)!.Layout);
    }

    [Fact]
    public void The_layout_defaults_to_a_row()
    {
        Assert.Equal(BotlingLayout.Horizontal, JsonSerializer.Deserialize<BotlingsConfig>("{}")!.Layout);
    }

    [Theory]
    [InlineData(null, "key", true)]
    [InlineData(null, "", false)]
    [InlineData(false, "key", false)]
    [InlineData(true, "key", true)]
    [InlineData(true, "", false)]
    public void The_local_network_is_on_only_when_set_up_with_a_key(bool? setting, string key, bool on)
    {
        // A config from before the setting existed had the network on whenever it held a key.
        Assert.Equal(on, new BotlingsConfig { LocalNetwork = setting, Token = key }.LocalNetworkOn);
    }

    [Fact]
    public void A_pairing_key_is_long_random_and_safe_to_paste()
    {
        var a = BotlingsConfig.NewPairingKey();
        var b = BotlingsConfig.NewPairingKey();

        Assert.NotEqual(a, b);
        Assert.True(a.Length >= 40);
        Assert.Matches("^[A-Za-z0-9_-]+$", a);
    }

    [Fact]
    public void A_new_relay_topic_is_a_plain_random_name()
    {
        var topic = RelaySettings.NewTopic();

        Assert.Matches("^botlings-[0-9a-f]{24}$", topic);
        Assert.NotEqual(topic, RelaySettings.NewTopic());
    }
}
