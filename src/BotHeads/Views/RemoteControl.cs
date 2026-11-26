using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace BotHeads.Views;

public enum RemoteButton
{
    Hide,
    Bigger,
    Smaller,
    Home,
}

/// <summary>The strip's remote: hide the whole app, and make the heads bigger or smaller.</summary>
public sealed class RemoteControl : Control
{
    const double W = 22, Pad = 1, Slot = 22;
    static readonly RemoteButton[] Order = [RemoteButton.Hide, RemoteButton.Bigger, RemoteButton.Smaller, RemoteButton.Home];

    bool _canGrow = true, _canShrink = true;

    public bool CanGrow
    {
        get => _canGrow;
        set { _canGrow = value; InvalidateVisual(); }
    }

    public bool CanShrink
    {
        get => _canShrink;
        set { _canShrink = value; InvalidateVisual(); }
    }

    public RemoteControl() => ToolTip.SetTip(this, "Hide BotHeads (bring it back from the tray icon)\n+ bigger heads\n- smaller heads\nTarget: back to the top centre");

    /// <summary>The button under a point in this control's coordinates, if any.</summary>
    public RemoteButton? ButtonAt(Point p)
    {
        var i = (int)Math.Floor((p.Y - Pad) / Slot);
        return p.X is >= 0 and <= W && i >= 0 && i < Order.Length ? Order[i] : null;
    }

    protected override Size MeasureOverride(Size availableSize) => new(W, Pad * 2 + Slot * Order.Length);

    public override void Render(DrawingContext ctx)
    {
        var body = new Rect(1, Pad, W - 2, Slot * Order.Length);
        var shell = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse("#474E59"), 0), new(Color.Parse("#2C3139"), 0.6), new(Color.Parse("#1F2329"), 1) },
        };
        ctx.DrawRectangle(shell, new Pen(new SolidColorBrush(Color.Parse("#14171B")), 1), body, 7, 7);

        for (var i = 0; i < Order.Length; i++)
        {
            var c = new Point(W / 2, Pad + Slot * i + Slot / 2);
            var enabled = Order[i] switch { RemoteButton.Bigger => _canGrow, RemoteButton.Smaller => _canShrink, _ => true };
            var pen = new Pen(new SolidColorBrush(Color.Parse("#C9D1DB"), enabled ? 1 : 0.3), 1.6, lineCap: PenLineCap.Round);
            switch (Order[i])
            {
                case RemoteButton.Hide:
                    DrawPower(ctx, pen, c);
                    break;
                case RemoteButton.Bigger:
                    ctx.DrawLine(pen, c + new Vector(-4.5, 0), c + new Vector(4.5, 0));
                    ctx.DrawLine(pen, c + new Vector(0, -4.5), c + new Vector(0, 4.5));
                    break;
                case RemoteButton.Smaller:
                    ctx.DrawLine(pen, c + new Vector(-4.5, 0), c + new Vector(4.5, 0));
                    break;
                case RemoteButton.Home:
                    ctx.DrawEllipse(null, pen, c, 3.6, 3.6);
                    ctx.DrawLine(pen, c + new Vector(0, -6), c + new Vector(0, -3.6));
                    ctx.DrawLine(pen, c + new Vector(0, 3.6), c + new Vector(0, 6));
                    ctx.DrawLine(pen, c + new Vector(-6, 0), c + new Vector(-3.6, 0));
                    ctx.DrawLine(pen, c + new Vector(3.6, 0), c + new Vector(6, 0));
                    break;
            }
        }
    }

    static void DrawPower(DrawingContext ctx, Pen pen, Point c)
    {
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            const double r = 4.6;
            g.BeginFigure(c + new Vector(-r * Math.Sin(0.7), -r * Math.Cos(0.7)), false);
            g.ArcTo(c + new Vector(r * Math.Sin(0.7), -r * Math.Cos(0.7)), new Size(r, r), 0, true, SweepDirection.CounterClockwise);
        }
        ctx.DrawGeometry(null, pen, arc);
        ctx.DrawLine(pen, c + new Vector(0, -5.8), c + new Vector(0, -1.2));
    }
}
