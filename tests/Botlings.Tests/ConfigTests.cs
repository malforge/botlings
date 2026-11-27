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
}
