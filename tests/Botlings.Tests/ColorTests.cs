using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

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
        var config = new BotlingsConfig { Agents = [new("Webshop", "Ida", 115, 1)] };
        var registry = new AgentRegistry(config);

        new BotlingsTools(registry).SetColor(@"C:\Code\Webshop", "violet");

        Assert.Equal(262, registry.All().Single(a => a.Name == "Ida").Hue);
        Assert.Equal(262, config.Agents.Single().Hue);
        Assert.Equal(1, config.Agents.Single().Number);
    }

    [Theory]
    [InlineData("white", true)]
    [InlineData(" WHITE ", true)]
    [InlineData("#FFFFFF", true)]
    [InlineData("#ffffff", true)]
    [InlineData("#808080", false)]
    [InlineData("teal", false)]
    public void White_is_read_apart_from_hues(string color, bool white)
    {
        Assert.Equal(white, ColorHue.IsWhite(color));
    }

    [Fact]
    public void Choosing_white_whitens_the_head_and_the_config_and_a_hue_undoes_it()
    {
        var config = new BotlingsConfig { Agents = [new("Webshop", "Ida", 115, 1)] };
        var registry = new AgentRegistry(config);
        var tools = new BotlingsTools(registry);

        tools.SetColor(@"C:\Code\Webshop", "white");

        Assert.True(registry.All().Single(a => a.Name == "Ida").White);
        Assert.True(config.Agents.Single().White);
        Assert.Equal(1, config.Agents.Single().Number);

        tools.SetColor(@"C:\Code\Webshop", "violet");

        Assert.False(registry.All().Single(a => a.Name == "Ida").White);
        Assert.False(config.Agents.Single().White);
        Assert.Equal(262, config.Agents.Single().Hue);
    }

    [Fact]
    public void A_white_agent_starts_white_from_the_config()
    {
        var registry = new AgentRegistry(new BotlingsConfig { Agents = [new("Botlings", "Botlings", 40, White: true)] });

        Assert.True(registry.All().Single(a => a.Name == "Botlings").White);
    }

    [Fact]
    public void A_peers_white_botling_stays_white()
    {
        var snapshot = new AgentSnapshot("Other Mac/Delia", "Delia", "Other Mac", AgentState.Done, null, DateTimeOffset.Now, false, false, 48, 5, White: true);

        Assert.True(PeerInput.Accept(snapshot)!.White);
    }
}
