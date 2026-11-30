using Botlings.Views;
using Xunit;

namespace Botlings.Tests;

/// <summary>A botling answers the pointer: it eases toward you on hover, squashes under a press and springs back on release.</summary>
public sealed class ReactionTests
{
    [Fact]
    public void Hover_eases_in_and_out()
    {
        var r = new Reaction();
        Assert.Equal(0, r.Hover(0));

        r.Enter(10);
        var halfway = r.Hover(10.05);
        Assert.InRange(halfway, 0.01, 0.99);
        Assert.Equal(1, r.Hover(11));

        r.Leave(20);
        Assert.Equal(1, r.Hover(20));
        Assert.Equal(0, r.Hover(21));
    }

    [Fact]
    public void Leaving_midway_turns_back_from_where_it_was()
    {
        var r = new Reaction();
        r.Enter(10);
        var reached = r.Hover(10.05);

        r.Leave(10.05);

        Assert.Equal(reached, r.Hover(10.05), 6);
        Assert.True(r.Hover(10.1) < reached);
    }

    [Fact]
    public void A_press_squashes_and_the_release_springs_past_rest_then_settles()
    {
        var r = new Reaction();
        Assert.Equal(1, r.Stretch(0));

        r.Press(10);
        Assert.True(r.Stretch(10.5) < 0.95);

        r.Release(10.5);
        var samples = Enumerable.Range(0, 40).Select(i => r.Stretch(10.5 + i * 0.01)).ToList();
        Assert.Contains(samples, s => s > 1.02);
        Assert.Equal(1, r.Stretch(12));
    }

    [Fact]
    public void It_cheers_only_after_a_press_is_released()
    {
        var r = new Reaction();
        r.Release(10);
        Assert.False(r.Cheering(10.1));

        r.Press(20);
        Assert.False(r.Cheering(20.1));
        r.Release(20.2);
        Assert.True(r.Cheering(20.3));
        Assert.False(r.Cheering(22));
    }

    [Fact]
    public void A_cancelled_press_springs_back_without_cheering()
    {
        var r = new Reaction();
        r.Press(10);
        r.Cancel(10.3);

        Assert.False(r.Cheering(10.4));
        Assert.NotEqual(1, r.Stretch(10.35));
    }

    [Fact]
    public void It_is_active_only_while_something_moves()
    {
        var r = new Reaction();
        Assert.False(r.Active(0));

        r.Enter(10);
        Assert.True(r.Active(100));
        r.Leave(100);
        Assert.True(r.Active(100.1));
        Assert.False(r.Active(102));

        r.Press(200);
        r.Release(200.1);
        Assert.True(r.Active(200.2));
        Assert.False(r.Active(202));
    }
}
