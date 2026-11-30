using Avalonia;
using Botlings.Views;
using Xunit;

namespace Botlings.Tests;

/// <summary>A press becomes a window drag only once the pointer leaves the system's drag distance on either axis.</summary>
public class DragThresholdTests
{
    static readonly Size Limit = new(4, 4);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 0)]
    [InlineData(0, -4)]
    [InlineData(3, 3)]
    [InlineData(-4, 4)]
    public void A_hand_that_wobbles_within_the_distance_still_clicks(double dx, double dy)
    {
        Assert.False(DragThreshold.Exceeded(new Vector(dx, dy), Limit));
    }

    [Theory]
    [InlineData(5, 0)]
    [InlineData(0, -5)]
    [InlineData(-4.5, 1)]
    public void Moving_past_the_distance_on_either_axis_drags(double dx, double dy)
    {
        Assert.True(DragThreshold.Exceeded(new Vector(dx, dy), Limit));
    }
}
