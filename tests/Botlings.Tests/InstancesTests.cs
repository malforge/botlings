using System.Text.Json;
using Avalonia;
using Botlings.Model;
using Botlings.Views;
using Xunit;

namespace Botlings.Tests;

/// <summary>A second instance is a profile: its own config, state and port, created from the menu.</summary>
public sealed class InstancesTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), $"botlings-instances-{Guid.NewGuid():N}");

    [Theory]
    [InlineData("home", true)]
    [InlineData("work-2", true)]
    [InlineData("a_b", true)]
    [InlineData("", false)]
    [InlineData("has space", false)]
    [InlineData("../evil", false)]
    [InlineData("default", false)]
    [InlineData("this-name-is-far-too-long-for-an-instance", false)]
    public void An_instance_name_is_a_plain_short_word(string name, bool valid)
    {
        Assert.Equal(valid, Instances.IsValidName(name));
    }

    [Fact]
    public void A_new_instance_gets_its_own_config_with_no_agents_and_no_network()
    {
        var folder = Instances.Create(_root, "home");

        Assert.Equal(Path.Combine(_root, "profiles", "home"), folder);
        var config = JsonSerializer.Deserialize<BotlingsConfig>(File.ReadAllText(Path.Combine(folder, "config.json")))!;
        Assert.Empty(config.Agents);
        Assert.False(config.LocalNetworkOn);
        Assert.Null(config.Relay);
        Assert.NotEqual(7777, config.Port);
    }

    [Fact]
    public void Each_instance_gets_a_port_no_other_instance_has_even_when_not_running()
    {
        var first = Instances.Create(_root, "home");
        var second = Instances.Create(_root, "lab");

        int Port(string folder) => JsonSerializer.Deserialize<BotlingsConfig>(File.ReadAllText(Path.Combine(folder, "config.json")))!.Port;
        Assert.NotEqual(Port(first), Port(second));
    }

    [Fact]
    public void An_existing_instance_is_not_overwritten()
    {
        Instances.Create(_root, "home");

        Assert.Throws<InvalidOperationException>(() => Instances.Create(_root, "home"));
        Assert.True(Instances.Exists(_root, "home"));
        Assert.False(Instances.Exists(_root, "lab"));
    }

    [Fact]
    public void A_second_instance_starts_clear_of_the_first()
    {
        var working = new PixelRect(0, 0, 1920, 1080);
        var window = new PixelSize(400, 160);

        var first = HomeSpot.For(working, window, BotlingLayout.Horizontal, 8);
        var second = HomeSpot.For(working, window, BotlingLayout.Horizontal, 8, slot: 1);
        var firstColumn = HomeSpot.For(working, new PixelSize(130, 600), BotlingLayout.Vertical, 8);
        var secondColumn = HomeSpot.For(working, new PixelSize(130, 600), BotlingLayout.Vertical, 8, slot: 1);

        Assert.True(second.Y >= first.Y + window.Height);
        Assert.Equal(first.X, second.X);
        Assert.True(secondColumn.X + 130 <= firstColumn.X);
        Assert.Equal(firstColumn.Y, secondColumn.Y);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
