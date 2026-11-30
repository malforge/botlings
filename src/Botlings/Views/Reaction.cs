namespace Botlings.Views;

/// <summary>
/// How a botling answers the pointer: it eases toward you while hovered, squashes under a press and springs back on
/// release, past its rest size and back. Times are seconds on any steady clock.
/// </summary>
public sealed class Reaction
{
    const double HoverIn = 0.18, HoverOut = 0.3, PressIn = 0.08, Squash = 0.12, Spring = 0.8, Cheer = 0.6;

    bool _over, _pressed, _clicked;
    double _hoverFrom, _hoverAt = double.NegativeInfinity, _pressAt, _releasedAt = double.NegativeInfinity;

    public void Enter(double now) => SetOver(true, now);

    public void Leave(double now) => SetOver(false, now);

    public void Press(double now)
    {
        _pressed = true;
        _pressAt = now;
    }

    /// <summary>The press ends in a click: it springs back and cheers.</summary>
    public void Release(double now) => Let(now, clicked: true);

    /// <summary>The press ends without a click, as when it becomes a drag: it springs back only.</summary>
    public void Cancel(double now) => Let(now, clicked: false);

    /// <summary>How far it has turned toward the pointer, from 0 to 1.</summary>
    public double Hover(double now)
    {
        var u = Math.Clamp((now - _hoverAt) / (_over ? HoverIn : HoverOut), 0, 1);
        return _hoverFrom + ((_over ? 1 : 0) - _hoverFrom) * u * u * (3 - 2 * u);
    }

    /// <summary>The head's height against its rest: below 1 squashed, above 1 stretched.</summary>
    public double Stretch(double now)
    {
        if (_pressed)
            return 1 - Squash * Math.Clamp((now - _pressAt) / PressIn, 0, 1);
        var u = now - _releasedAt;
        return u is >= 0 and < Spring ? 1 - Squash * Math.Exp(-7 * u) * Math.Cos(18 * u) : 1;
    }

    /// <summary>A moment of delight right after a click.</summary>
    public bool Cheering(double now) => _clicked && now - _releasedAt is >= 0 and < Cheer;

    /// <summary>Whether anything is still moving, so the botling needs redrawing.</summary>
    public bool Active(double now) => _over || _pressed || now - _hoverAt < HoverOut || now - _releasedAt < Spring;

    void SetOver(bool over, double now)
    {
        if (over == _over)
            return;
        _hoverFrom = Hover(now);
        _over = over;
        _hoverAt = now;
    }

    void Let(double now, bool clicked)
    {
        if (!_pressed)
            return;
        _pressed = false;
        _clicked = clicked;
        _releasedAt = now;
    }
}
