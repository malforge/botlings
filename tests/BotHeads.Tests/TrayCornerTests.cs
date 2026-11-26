using Avalonia;
using BotHeads.Views;
using Xunit;

namespace BotHeads.Tests;

public class TrayCornerTests
{
    static readonly PixelRect Screen = new(0, 0, 2560, 1440);

    [Fact]
    public void A_bottom_taskbar_puts_the_tray_bottom_right()
    {
        Assert.Equal(new PixelPoint(2560, 1440), TrayCorner.For(Screen, new PixelRect(0, 0, 2560, 1392), mac: false));
    }

    [Fact]
    public void A_menu_bar_puts_the_tray_top_right()
    {
        Assert.Equal(new PixelPoint(2560, 0), TrayCorner.For(Screen, new PixelRect(0, 37, 2560, 1403), mac: true));
    }

    [Fact]
    public void A_left_taskbar_puts_the_tray_bottom_left()
    {
        Assert.Equal(new PixelPoint(0, 1440), TrayCorner.For(Screen, new PixelRect(62, 0, 2498, 1440), mac: false));
    }

    [Theory]
    [InlineData(false, 2560, 1440)]
    [InlineData(true, 2560, 0)]
    public void A_hidden_bar_falls_back_to_the_platform_corner(bool mac, int x, int y)
    {
        Assert.Equal(new PixelPoint(x, y), TrayCorner.For(Screen, Screen, mac));
    }

    [Fact]
    public void A_second_screen_keeps_its_own_offset()
    {
        var right = new PixelRect(2560, 0, 1920, 1080);
        Assert.Equal(new PixelPoint(4480, 1080), TrayCorner.For(right, new PixelRect(2560, 0, 1920, 1032), mac: false));
    }
}
