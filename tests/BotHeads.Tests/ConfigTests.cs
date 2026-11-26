using System.Text.Json;
using BotHeads.Model;
using Xunit;

namespace BotHeads.Tests;

public class ConfigTests
{
    [Fact]
    public void Saved_config_holds_the_agents_once()
    {
        var json = JsonSerializer.Serialize(new BotHeadsConfig { Agents = [new("Webshop", "Ida")] });

        Assert.DoesNotContain("Mappings", json);
    }

    [Fact]
    public void The_layout_is_saved_by_name_and_read_back()
    {
        var json = JsonSerializer.Serialize(new BotHeadsConfig { Layout = HeadLayout.Vertical });

        Assert.Contains("\"Vertical\"", json);
        Assert.Equal(HeadLayout.Vertical, JsonSerializer.Deserialize<BotHeadsConfig>(json)!.Layout);
    }

    [Fact]
    public void The_layout_defaults_to_a_row()
    {
        Assert.Equal(HeadLayout.Horizontal, JsonSerializer.Deserialize<BotHeadsConfig>("{}")!.Layout);
    }
}
