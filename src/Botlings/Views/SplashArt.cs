using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Botlings.Model;

namespace Botlings.Views;

/// <summary>
/// The splash: a cartoon title, each letter bobbing and tilting on its own beat, beside a very happy botling hopping
/// among sparkles.
/// </summary>
public sealed class SplashArt : Control
{
    const string Title = "Botlings";
    const double TitleSize = 104, BotlingScale = 2.4, Width0 = 760, Height0 = 340;
    const double TitleX = 285, Baseline = 210;

    static readonly Typeface TitleFace = new(new FontFamily("avares://Botlings/Assets/Fonts#Luckiest Guy"));
    static readonly IPen Outline = new Pen(new SolidColorBrush(Color.Parse("#2A1748")), 11, lineJoin: PenLineJoin.Round);
    static readonly IBrush Shadow = new SolidColorBrush(Color.Parse("#2A1748"), 0.45);
    static readonly IBrush Fill = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new(Color.Parse("#FFF6A8"), 0), new(Color.Parse("#FFD43B"), 0.45), new(Color.Parse("#FF8A1F"), 1) },
    };
    static readonly IBrush Shine = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF), 0), new(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 0.5) },
    };

    readonly Botling _botling = new(new AgentSnapshot(
        "splash", "", "", AgentState.Idle, null, DateTimeOffset.Now, false, false, Hue: 190,
        Emote: "ecstatic", EmoteUntil: DateTimeOffset.MaxValue)) { Bare = true };

    readonly (Geometry Glyph, double Advance)[] _letters;

    public SplashArt()
    {
        Width = Width0;
        Height = Height0;
        _letters = [.. Title.Select(ch =>
        {
            var ft = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, TitleFace, TitleSize, Fill);
            return (ft.BuildGeometry(new Point(-ft.Width / 2, -ft.Baseline))!, ft.WidthIncludingTrailingWhitespace);
        })];
    }

    /// <summary>Animation clock in seconds.</summary>
    public double Time { get; set; }

    public override void Render(DrawingContext ctx)
    {
        var t = Time;
        DrawCard(ctx, t);
        DrawBotling(ctx, t);
        DrawSparkles(ctx, t);
        DrawTitle(ctx, t);
    }

    static readonly IBrush Card = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new(Color.Parse("#4B2A8C"), 0), new(Color.Parse("#2A1658"), 0.6), new(Color.Parse("#1A0D3A"), 1) },
    };
    static readonly IPen CardEdge = new Pen(new SolidColorBrush(Color.Parse("#FFD43B"), 0.85), 4);
    static readonly IPen CardInner = new Pen(new SolidColorBrush(Color.Parse("#2A1748")), 3);

    /// <summary>A title card: deep purple, gold rim, and slow rays turning behind the botling.</summary>
    static void DrawCard(DrawingContext ctx, double t)
    {
        var card = new Rect(10, 10, Width0 - 20, Height0 - 20);
        ctx.DrawRectangle(new SolidColorBrush(Colors.Black, 0.35), null, card.Translate(new Vector(0, 6)), 40, 40);
        ctx.DrawRectangle(Card, null, card, 40, 40);
        using (ctx.PushClip(new RoundedRect(card, 40)))
        {
            var centre = new Point(150, 170);
            var ray = new SolidColorBrush(Color.Parse("#FFFFFF"), 0.06);
            for (var k = 0; k < 12; k++)
            {
                var a = t * 0.25 + k * Math.PI / 6;
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    g.BeginFigure(centre, true);
                    g.LineTo(centre + new Vector(Math.Cos(a - 0.12), Math.Sin(a - 0.12)) * 600);
                    g.LineTo(centre + new Vector(Math.Cos(a + 0.12), Math.Sin(a + 0.12)) * 600);
                    g.EndFigure(true);
                }
                ctx.DrawGeometry(ray, null, geo);
            }
            ctx.DrawEllipse(new RadialGradientBrush
            {
                GradientStops = { new(Color.FromArgb(0x70, 0x8F, 0xE3, 0xFF), 0), new(Color.FromArgb(0, 0x8F, 0xE3, 0xFF), 1) },
            }, null, centre, 150, 150);
        }
        ctx.DrawRectangle(null, CardInner, card.Deflate(5), 35, 35);
        ctx.DrawRectangle(null, CardEdge, card, 40, 40);
    }

    void DrawBotling(DrawingContext ctx, double t)
    {
        // A hop: up on a sine, squashed as it lands and stretched as it takes off.
        var beat = t * 2.6;
        var lift = Math.Abs(Math.Sin(beat));
        var squash = 1 + (1 - lift) * 0.08;
        var x = 150;
        var foot = 292;
        ctx.DrawEllipse(new SolidColorBrush(Colors.Black, 0.22 - lift * 0.1), null, new Point(x, foot + 4), 52 - lift * 12, 8 - lift * 2);
        _botling.Phase = t;
        // Anchored at the bottom of its shell, which stands on the shadow.
        var m = Matrix.CreateTranslation(-52, -70)
            * Matrix.CreateScale(BotlingScale * squash, BotlingScale / squash)
            * Matrix.CreateRotation(Math.Sin(beat) * 0.07)
            * Matrix.CreateTranslation(x, foot - lift * 34);
        using (ctx.PushTransform(m))
            _botling.Render(ctx);
    }

    static readonly (double X, double Y, double Size, double Speed, string Color)[] Sparkles =
    [
        (52, 70, 13, 3.1, "#FFE45C"),
        (258, 58, 10, 2.3, "#FFFFFF"),
        (268, 160, 8, 3.7, "#FF8FB1"),
        (40, 200, 9, 2.8, "#8FE3FF"),
        (236, 262, 7, 3.3, "#FFE45C"),
        (150, 36, 8, 2.6, "#FF8FB1"),
        (690, 60, 9, 2.9, "#FFFFFF"),
        (470, 290, 7, 3.5, "#8FE3FF"),
    ];

    static void DrawSparkles(DrawingContext ctx, double t)
    {
        for (var i = 0; i < Sparkles.Length; i++)
        {
            var (x, y, size, speed, color) = Sparkles[i];
            var pulse = 0.35 + 0.65 * Math.Abs(Math.Sin(t * speed + i));
            Star(ctx, new Point(x, y), size * pulse, t * 0.8 + i, Color.Parse(color), pulse);
        }
    }

    /// <summary>A four-pointed twinkle.</summary>
    static void Star(DrawingContext ctx, Point c, double r, double turn, Color color, double alpha)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            for (var k = 0; k < 8; k++)
            {
                var a = turn * 0.3 + k * Math.PI / 4;
                var len = k % 2 == 0 ? r : r * 0.28;
                var p = c + new Vector(Math.Cos(a) * len, Math.Sin(a) * len);
                if (k == 0)
                    g.BeginFigure(p, true);
                else
                    g.LineTo(p);
            }
            g.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(color, alpha), null, geo);
    }

    void DrawTitle(DrawingContext ctx, double t)
    {
        var x = TitleX;
        for (var i = 0; i < _letters.Length; i++)
        {
            var (glyph, advance) = _letters[i];
            var centre = x + advance / 2;
            var bob = Math.Sin(t * 3.2 - i * 0.7) * 7;
            var tilt = (i % 2 == 0 ? -4 : 4) + Math.Sin(t * 2.1 - i * 0.9) * 4;
            var m = Matrix.CreateRotation(tilt * Math.PI / 180) * Matrix.CreateTranslation(centre, Baseline + bob);
            using (ctx.PushTransform(Matrix.CreateTranslation(5, 8) * m))
                ctx.DrawGeometry(Shadow, new Pen(Shadow, 11, lineJoin: PenLineJoin.Round), glyph);
            using (ctx.PushTransform(m))
            {
                ctx.DrawGeometry(Fill, Outline, glyph);
                using (ctx.PushGeometryClip(glyph))
                    ctx.DrawGeometry(Shine, null, glyph);
            }
            x += advance - 6;
        }
    }
}
