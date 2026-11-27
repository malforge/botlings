using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

public class BotlingScaleTests
{
    [Fact]
    public void Steps_up_and_down_and_stops_at_the_ends()
    {
        Assert.True(BotlingScale.Bigger(1.0) > 1.0);
        Assert.True(BotlingScale.Smaller(1.0) < 1.0);
        Assert.Equal(BotlingScale.Largest, BotlingScale.Bigger(BotlingScale.Largest));
        Assert.Equal(BotlingScale.Smallest, BotlingScale.Smaller(BotlingScale.Smallest));
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(99)]
    [InlineData(double.NaN)]
    [InlineData(0.93)]
    public void A_saved_size_off_the_steps_snaps_to_the_nearest_one(double saved)
    {
        Assert.Contains(BotlingScale.Snap(saved), BotlingScale.Steps);
    }
}
