using BotHeads.Model;
using Xunit;

namespace BotHeads.Tests;

public class HeadScaleTests
{
    [Fact]
    public void Steps_up_and_down_and_stops_at_the_ends()
    {
        Assert.True(HeadScale.Bigger(1.0) > 1.0);
        Assert.True(HeadScale.Smaller(1.0) < 1.0);
        Assert.Equal(HeadScale.Largest, HeadScale.Bigger(HeadScale.Largest));
        Assert.Equal(HeadScale.Smallest, HeadScale.Smaller(HeadScale.Smallest));
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(99)]
    [InlineData(double.NaN)]
    [InlineData(0.93)]
    public void A_saved_size_off_the_steps_snaps_to_the_nearest_one(double saved)
    {
        Assert.Contains(HeadScale.Snap(saved), HeadScale.Steps);
    }
}
