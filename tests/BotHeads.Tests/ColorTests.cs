using BotHeads.Model;
using BotHeads.Server;
using Xunit;

namespace BotHeads.Tests;

public class ColorTests
{
    [Theory]
    [InlineData("teal", 175)]
    [InlineData("TEAL", 175)]
    [InlineData("200", 200)]
    [InlineData("-30", 330)]
    [InlineData("400", 40)]
    [InlineData("#FF0000", 0)]
    [InlineData("#00FF00", 120)]
    [InlineData("#0000FF", 240)]
    public void Reads_names_degrees_and_hex(string color, int hue)
    {
        Assert.Equal(hue, ColorHue.Parse(color));
    }

    [Theory]
    [InlineData("#808080")]
    [InlineData("chartreuse-ish")]
    [InlineData("#12")]
    public void Rejects_greys_and_unknowns(string color)
    {
        Assert.Null(ColorHue.Parse(color));
    }

    [Fact]
    public void Chosen_colour_updates_the_head_and_the_config()
    {
        var config = new BotHeadsConfig { Agents = [new("Webshop", "Ida", 115, 1)] };
        var registry = new AgentRegistry(config);

        new BotHeadsTools(registry).SetColor(@"C:\Code\Webshop", "violet");

        Assert.Equal(262, registry.All().Single(a => a.Name == "Ida").Hue);
        Assert.Equal(262, config.Agents.Single().Hue);
        Assert.Equal(1, config.Agents.Single().Number);
    }
}
