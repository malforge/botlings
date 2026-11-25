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
}
