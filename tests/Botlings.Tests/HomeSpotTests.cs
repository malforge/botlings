using Avalonia;
using Botlings.Model;
using Botlings.Views;
using Xunit;

namespace Botlings.Tests;

public class HomeSpotTests
{
    static readonly PixelRect Working = new(0, 37, 2560, 1403);

    [Fact]
    public void A_row_goes_top_centre()
    {
        Assert.Equal(new PixelPoint(980, 45), HomeSpot.For(Working, new PixelSize(600, 200), BotlingLayout.Horizontal, 8));
    }

    [Fact]
    public void A_column_goes_top_right()
    {
        Assert.Equal(new PixelPoint(2432, 45), HomeSpot.For(Working, new PixelSize(120, 700), BotlingLayout.Vertical, 8));
    }

    [Fact]
    public void A_second_screen_keeps_its_own_offset()
    {
        var right = new PixelRect(2560, 0, 1920, 1040);
        Assert.Equal(new PixelPoint(4352, 8), HomeSpot.For(right, new PixelSize(120, 700), BotlingLayout.Vertical, 8));
    }
}
