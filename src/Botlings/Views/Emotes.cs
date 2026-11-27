using Avalonia;
using Avalonia.Media;

namespace Botlings.Views;

/// <summary>Faces for the short-lived emotes. Each draws both eyes and the mouth on the visor.</summary>
static class Emotes
{
    static readonly IBrush Lid = new SolidColorBrush(Color.Parse("#0B0E12"));

    public static void Draw(DrawingContext ctx, string emote, Point eyes, double eyeDx, Point mouth, double t)
    {
        var left = eyes + new Vector(-eyeDx, 0);
        var right = eyes + new Vector(eyeDx, 0);

        switch (emote)
        {
            case "happy":
            {
                var c = Color.Parse("#FFD84D");
                Botling.Arc(ctx, left, 5.5, 4, c, 1);
                Botling.Arc(ctx, right, 5.5, 4, c, 1);
                Grin(ctx, mouth, 7, c);
                break;
            }
            case "ecstatic":
            {
                // The splash's face: squeezed-shut eyes, a wide open grin with a tongue, and blushing cheeks.
                var c = Color.Parse("#FFD84D");
                Botling.Arc(ctx, left + new Vector(0, 0.5), 6.5, 5, c, 1);
                Botling.Arc(ctx, right + new Vector(0, 0.5), 6.5, 5, c, 1);
                Laugh(ctx, mouth + new Vector(0, -1), 9, c);
                var blush = new SolidColorBrush(Color.Parse("#FF6F91"), 0.55);
                ctx.DrawEllipse(blush, null, left + new Vector(-6, 9), 4, 2.4);
                ctx.DrawEllipse(blush, null, right + new Vector(6, 9), 4, 2.4);
                break;
            }
            case "sad":
            {
                var c = Color.Parse("#6FA8FF");
                foreach (var (eye, side) in new[] { (left, -1), (right, 1) })
                {
                    Botling.Oval(ctx, eye + new Vector(0, 1), 5, 4, c, 0.9);
                    // Lid slopes down to the outside, so the inner corners rise.
                    Slant(ctx, eye + new Vector(0, 1), 5, side, innerHigh: true);
                }
                var drop = (t * 0.9) % 1;
                ctx.DrawEllipse(new SolidColorBrush(c, 1 - drop), null, right + new Vector(4, 6 + drop * 6), 1.3, 1.8);
                Curve(ctx, mouth + new Vector(0, 1.5), 5.5, -3, c);
                break;
            }
            case "surprised":
            {
                var c = Color.Parse("#BFE6FF");
                Botling.Oval(ctx, left + new Vector(0, -1), 6.5, 6.5, c, 1);
                Botling.Oval(ctx, right + new Vector(0, -1), 6.5, 6.5, c, 1);
                ctx.DrawEllipse(new SolidColorBrush(c, 0.25), null, mouth, 4.5, 5);
                ctx.DrawEllipse(null, new Pen(new SolidColorBrush(c), 1.8), mouth, 2.6, 3.2);
                break;
            }
            case "wink":
            {
                var c = Color.Parse("#4DF0A0");
                Botling.Arc(ctx, left, 5.5, 4, c, 1);
                Botling.Oval(ctx, right, 5.5, 4, c, 1);
                Curve(ctx, mouth + new Vector(1.5, -1), 6, 3.5, c, tilt: -1.5);
                break;
            }
            case "love":
            {
                var c = Color.Parse("#FF7EB6");
                var beat = 1 + 0.12 * Math.Max(0, Math.Sin(t * 7));
                Heart(ctx, left, 6 * beat, c);
                Heart(ctx, right, 6 * beat, c);
                Curve(ctx, mouth, 6, 4, c);
                break;
            }
            case "angry":
            {
                var c = Color.Parse("#FF5A5A");
                foreach (var (eye, side) in new[] { (left, -1), (right, 1) })
                {
                    Botling.Oval(ctx, eye + new Vector(0, 1), 5, 4, c, 1);
                    Slant(ctx, eye + new Vector(0, 1), 5, side, innerHigh: false);
                }
                Botling.Line(ctx, mouth + new Vector(0, 1), 5, 0, c, 1);
                break;
            }
            case "confused":
            {
                var c = Color.Parse("#C9A8FF");
                Botling.Oval(ctx, left + new Vector(0, 1), 4, 3, c, 1);
                Botling.Oval(ctx, right + new Vector(0, -1.5), 6, 5.5, c, 1);
                Wave(ctx, mouth, 6, c, t);
                break;
            }
        }
    }

    /// <summary>Covers the top of an eye with a sloped lid. Inner-high reads sad; inner-low reads angry.</summary>
    static void Slant(DrawingContext ctx, Point eye, double r, int side, bool innerHigh)
    {
        var inner = eye.X - side * (r + 2);
        var outer = eye.X + side * (r + 2);
        var innerY = innerHigh ? eye.Y - r * 0.9 : eye.Y - r * 0.05;
        var outerY = innerHigh ? eye.Y - r * 0.05 : eye.Y - r * 0.9;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(inner, innerY), true);
            g.LineTo(new Point(outer, outerY));
            g.LineTo(new Point(outer, eye.Y - r - 6));
            g.LineTo(new Point(inner, eye.Y - r - 6));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(Lid, null, geo);
    }

    /// <summary>A wide open laughing mouth with a tongue.</summary>
    static void Laugh(DrawingContext ctx, Point c, double half, Color color)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X - half, c.Y - 2.5), true);
            g.LineTo(new Point(c.X + half, c.Y - 2.5));
            g.CubicBezierTo(new Point(c.X + half, c.Y + 8), new Point(c.X - half, c.Y + 8), new Point(c.X - half, c.Y - 2.5));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25), 4.5, lineJoin: PenLineJoin.Round), geo);
        ctx.DrawGeometry(new SolidColorBrush(color, 0.95), null, geo);
        using (ctx.PushGeometryClip(geo))
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#FF6F91")), null, new Point(c.X, c.Y + 7), half * 0.55, 3.6);
    }

    static void Grin(DrawingContext ctx, Point c, double half, Color color)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X - half, c.Y - 2), true);
            g.LineTo(new Point(c.X + half, c.Y - 2));
            g.CubicBezierTo(new Point(c.X + half * 0.9, c.Y + 5), new Point(c.X - half * 0.9, c.Y + 5), new Point(c.X - half, c.Y - 2));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25), 4, lineJoin: PenLineJoin.Round), geo);
        ctx.DrawGeometry(new SolidColorBrush(color, 0.9), null, geo);
    }

    /// <summary>A mouth curve: positive depth smiles, negative frowns.</summary>
    static void Curve(DrawingContext ctx, Point c, double half, double depth, Color color, double tilt = 0)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X - half, c.Y - depth / 2 - tilt), false);
            g.QuadraticBezierTo(new Point(c.X, c.Y + depth * 1.1), new Point(c.X + half, c.Y - depth / 2 + tilt));
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25), 5, lineCap: PenLineCap.Round), geo);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color), 1.8, lineCap: PenLineCap.Round), geo);
    }

    static void Wave(DrawingContext ctx, Point c, double half, Color color, double t)
    {
        var amp = 1.6 + 0.4 * Math.Sin(t * 3);
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X - half, c.Y), false);
            g.CubicBezierTo(new Point(c.X - half / 2, c.Y - amp * 2), new Point(c.X - half / 4, c.Y + amp * 2), new Point(c.X, c.Y));
            g.CubicBezierTo(new Point(c.X + half / 4, c.Y - amp * 2), new Point(c.X + half / 2, c.Y + amp * 2), new Point(c.X + half, c.Y));
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25), 5, lineCap: PenLineCap.Round), geo);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color), 1.8, lineCap: PenLineCap.Round), geo);
    }

    static void Heart(DrawingContext ctx, Point c, double size, Color color)
    {
        var s = size / 6;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X, c.Y + 5 * s), true);
            g.CubicBezierTo(new Point(c.X - 7 * s, c.Y), new Point(c.X - 5 * s, c.Y - 6 * s), new Point(c.X, c.Y - 2.5 * s));
            g.CubicBezierTo(new Point(c.X + 5 * s, c.Y - 6 * s), new Point(c.X + 7 * s, c.Y), new Point(c.X, c.Y + 5 * s));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.3), 4, lineJoin: PenLineJoin.Round), geo);
        ctx.DrawGeometry(new SolidColorBrush(color), null, geo);
    }
}
