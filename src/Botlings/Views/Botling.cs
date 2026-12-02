using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Botlings.Model;

namespace Botlings.Views;

/// <summary>
/// One botling: a hovering robot head, a glossy white shell with a dark visor whose LED eyes show the state.
/// Drawn by hand so every state is a change of appearance, never of size.
/// </summary>
public sealed class Botling : Control
{
    const double W = 104, H = 142, Cx = W / 2;
    const double HeadTop = 8, HeadBottom = 68, HeadHalfWidth = 29;
    const double VisorY = 45, EyeY = 40.5, EyeDx = 10.5, MouthY = 53;

    static readonly Typeface Face = new("Inter", FontStyle.Normal, FontWeight.SemiBold);
    static readonly Typeface NumberFace = new("Inter", FontStyle.Normal, FontWeight.ExtraBold);
    static readonly IBrush Pill = new SolidColorBrush(Color.FromArgb(0xC8, 0x14, 0x17, 0x1C));
    static readonly IBrush ShellOff = Vertical("#C9CED4", "#AEB4BB", "#8B9198");
    static readonly IBrush Visor = Vertical("#20262E", "#07090C", "#151A20");
    static readonly IPen ShellEdge = new Pen(new SolidColorBrush(Color.Parse("#8E98A3")), 1);
    static readonly Geometry HeadShape = Egg();

    AgentSnapshot _agent;
    Color _accent;
    IBrush _shell = null!;
    Color _numberInk;
    int _hue;
    readonly double _offset;
    readonly Reaction _reaction = new();
    Point _pointer;

    static double Now => Environment.TickCount64 / 1000.0;

    public Botling(AgentSnapshot agent)
    {
        _agent = agent;
        var hash = agent.Name.Aggregate(17, (h, c) => h * 31 + char.ToLowerInvariant(c));
        _offset = Math.Abs(hash % 1000) / 100.0;
        Tint(agent.Hue ?? Math.Abs(hash % 360), agent.White);
        Width = W;
        Height = H;
        Cursor = new Cursor(StandardCursorType.Hand);
        SyncDrones(agent.Drones, Now);
        UpdateTip();
    }

    public AgentSnapshot Agent
    {
        get => _agent;
        set
        {
            if ((value.Hue is { } hue && hue != _agent.Hue) || value.White != _agent.White)
                Tint(value.Hue ?? _hue, value.White);
            _agent = value;
            SyncDrones(value.Drones, Now);
            UpdateTip();
            InvalidateVisual();
        }
    }

    /// <summary>Idle and offline botlings are powered down: resting low and perfectly still.</summary>
    static bool PoweredDown(AgentState state) => state is AgentState.Idle or AgentState.Offline;

    /// <summary>Keeps drawing a moment past an emote's end so the face settles back.</summary>
    public bool Animated =>
        (!PoweredDown(_agent.State) && !_agent.Silent) || _agent.EmoteUntil > DateTimeOffset.Now.AddSeconds(-1) || _reaction.Active(Now) || _drones.Count > 0;

    /// <summary>Sleeping without an emote: animates only when another botling is moving and the window redraws anyway.</summary>
    public bool Dozing => _agent.State == AgentState.Sleeping && !_agent.Emoting && !_reaction.Active(Now) && _drones.Count == 0;

    /// <summary>Set by the window when nothing else moves: a dozing botling then holds still with a single Z.</summary>
    public bool LowPower { get; set; }

    OutfitArt? _outfit;

    /// <summary>Accessories drawn over the botling, or null for none.</summary>
    public OutfitArt? Outfit
    {
        get => _outfit;
        set
        {
            _outfit = value;
            InvalidateVisual();
        }
    }

    /// <summary>Draws the botling alone, without its name, detail or shadow, for a scene that places it itself.</summary>
    public bool Bare { get; init; }

    /// <summary>Animation clock in seconds, advanced by the window.</summary>
    public double Phase { get; set; }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _pointer = e.GetPosition(this);
        _reaction.Enter(Now);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointer = e.GetPosition(this);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _reaction.Leave(Now);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            _reaction.Press(Now);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton == MouseButton.Left)
            _reaction.Release(Now);
    }

    // A press that turns into a window drag loses the pointer without a release.
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _reaction.Cancel(Now);
    }

    public override void Render(DrawingContext ctx)
    {
        var state = _agent.State;
        var now = Now;
        var near = _reaction.Hover(now);
        var emote = _agent.Emoting ? _agent.Emote : _reaction.Cheering(now) ? "happy" : null;
        var still = (PoweredDown(state) || _agent.Silent || (Dozing && LowPower)) && emote is null;
        var t = still ? 0 : Phase + _offset;

        var hover = emote is not null ? Math.Sin(t * 2.4) * 2.5 : state switch
        {
            AgentState.Offline or AgentState.Idle => 6,
            AgentState.Sleeping => 4.5 + Math.Sin(t * 0.35) * 1,
            AgentState.NeedsYou => -2 - Math.Abs(Math.Sin(t * 3.2)) * 5,
            _ => Math.Sin(t * 1.7) * 2.5,
        };

        // Hovered, it perks up toward you. One already calling for you hops eagerly instead; a sleeper stays down.
        var perk = 0.0;
        if (state == AgentState.NeedsYou && emote is null)
            hover += (-2 - Math.Abs(Math.Sin(t * 5.5)) * 9 - hover) * near;
        else if (state != AgentState.Sleeping)
        {
            hover -= (state == AgentState.Offline ? 2 : 4) * near;
            perk = 0.05 * near;
        }

        if (!Bare)
            DrawShadow(ctx, hover);
        var drones = Bare ? new List<DronePlace>() : PlaceDrones(now, hover);
        foreach (var drone in drones.Where(d => d.Depth < 0))
            DrawDrone(ctx, drone, now);

        // Squash and stretch about the bottom of the head, keeping its volume.
        var stretch = _reaction.Stretch(now);
        var body = Matrix.CreateTranslation(-Cx, -HeadBottom)
            * Matrix.CreateScale((1 + perk) * (1 + (1 - stretch) * 0.6), (1 + perk) * stretch)
            * Matrix.CreateTranslation(Cx, HeadBottom + hover);

        using (ctx.PushTransform(body))
        {
            DrawBuiltIn(ctx, state, emote, t, Gaze(hover, near), near);
            if (Outfit is { } outfit)
                DrawOutfit(ctx, outfit, state);
        }
        foreach (var drone in drones.Where(d => d.Depth >= 0))
            DrawDrone(ctx, drone, now);

        if (Bare)
            return;
        DrawLabel(ctx, _agent.Name, 86, 12, Brushes.White);
        var detail = _agent.Silent && emote is null ? "silent?" : _agent.Detail ?? Badge(state);
        if (detail is not null)
            DrawDetail(ctx, detail, 102, new SolidColorBrush(StateColor(state)));
    }

    /// <summary>One subagent's drone: when it left the dock, and when it set off back, if it has.</summary>
    sealed class Drone(double born, double slot, int number)
    {
        public double Born { get; } = born;
        public double? Leaving { get; set; }
        public double Slot { get; set; } = slot;
        public int Seed { get; } = Random.Shared.Next(1000);
        public int Number { get; } = number;
    }

    readonly record struct DronePlace(Point At, double Depth, double Scale, int Seed, int Number);

    const int MostDrones = 8;
    const double DroneFlight = 0.9, DroneSpin = 0.6, DroneSize = 1.8, WaistY = 60, OrbitX = 40, OrbitY = 8;
    readonly List<Drone> _drones = [];
    int _launched;
    double _dronesDrawn;

    /// <summary>
    /// Launches a drone from the dock on the botling's back for each new subagent, and sends the latest ones home when
    /// their subagents finish.
    /// </summary>
    void SyncDrones(int count, double now)
    {
        count = Math.Clamp(count, 0, MostDrones);
        var flying = _drones.Where(d => d.Leaving is null).ToList();
        for (var i = flying.Count; i < count; i++)
            _drones.Add(new Drone(now, i * Math.Tau / count, _launched++));
        for (var i = flying.Count; i > count; i--)
            flying[i - 1].Leaving = now;
    }

    /// <summary>
    /// Where each drone is this frame. Flying ones share the orbit round the waist evenly, easing apart as others join or
    /// leave; one launching or returning travels between the orbit and the dock behind the botling.
    /// </summary>
    List<DronePlace> PlaceDrones(double now, double hover)
    {
        _drones.RemoveAll(d => d.Leaving is { } left && now - left >= DroneFlight);
        var dt = Math.Clamp(now - _dronesDrawn, 0, 0.1);
        _dronesDrawn = now;
        var flying = _drones.Where(d => d.Leaving is null).ToList();
        for (var i = 0; i < flying.Count; i++)
        {
            var target = i * Math.Tau / flying.Count;
            flying[i].Slot += (target - flying[i].Slot) * Math.Min(1, dt * 2.5);
        }

        var dock = new Point(Cx, WaistY - 10 + hover);
        var places = new List<DronePlace>(_drones.Count);
        foreach (var drone in _drones)
        {
            var angle = now * DroneSpin + drone.Slot;
            var depth = Math.Sin(angle);
            var orbit = new Point(Cx + OrbitX * Math.Cos(angle), WaistY + hover + OrbitY * depth);
            var progress = drone.Leaving is { } left ? 1 - (now - left) / DroneFlight : (now - drone.Born) / DroneFlight;
            var e = EaseInOut(Math.Clamp(progress, 0, 1));
            var at = new Point(dock.X + (orbit.X - dock.X) * e, dock.Y + (orbit.Y - dock.Y) * e);
            // It leaves and enters the dock behind the botling, coming round to the front only once well clear.
            var shownDepth = e < 1 ? -1 + (depth + 1) * e * e : depth;
            places.Add(new DronePlace(at, shownDepth, DroneSize * (0.4 + 0.6 * e) * (1 + 0.12 * shownDepth), drone.Seed, drone.Number));
        }
        return places;
    }

    static double EaseInOut(double x) => x < 0.5 ? 2 * x * x : 1 - Math.Pow(-2 * x + 2, 2) / 2;

    /// <summary>Where an outfit's own drone goes, centred on the drone and about the size of the drawn one.</summary>
    const double OutfitDroneHeight = 11;

    /// <summary>
    /// The outfit's drone picture, one frame of its strip: the frames play at the outfit's rate, each drone starting at its
    /// own point in them so a botling's drones never move in step.
    /// </summary>
    static void DrawOutfitDrone(DrawingContext ctx, Bitmap strip, OutfitFiles files, double now, int seed)
    {
        var frames = Math.Clamp(files.DroneFrames, 1, OutfitFolder.MostDroneFrames);
        var frameWidth = strip.Size.Width / frames;
        var frame = files.DroneFps > 0 ? (int)(now * files.DroneFps + seed) % frames : 0;
        var width = OutfitDroneHeight * frameWidth / strip.Size.Height;
        using (ctx.PushRenderOptions(Smooth))
            ctx.DrawImage(strip, new Rect(frame * frameWidth, 0, frameWidth, strip.Size.Height), new Rect(-width / 2, -6, width, OutfitDroneHeight));
    }

    /// <summary>A subagent's drone, as the outfit dresses it, else a tiny copy of the botling's head, dimmer when it passes behind.</summary>
    void DrawDrone(DrawingContext ctx, DronePlace drone, double now)
    {
        var bob = Math.Sin(now * 1.6 + drone.Seed) * 0.7;
        using var _ = ctx.PushTransform(Matrix.CreateScale(drone.Scale, drone.Scale) * Matrix.CreateTranslation(drone.At.X, drone.At.Y + bob));
        using var __ = ctx.PushOpacity(drone.Depth < 0 ? 0.55 + 0.45 * (1 + drone.Depth) : 1);
        if (Outfit is { } outfit && outfit.Drone(drone.Number, _agent.State == AgentState.Offline ? null : _accent) is { } dressed)
        {
            DrawOutfitDrone(ctx, dressed, outfit.Files, now, drone.Seed);
            return;
        }
        ctx.DrawEllipse(_shell, ShellEdge, new Point(0, 0), 3.4, 3.7);
        ctx.DrawEllipse(Visor, null, new Point(0, 0.5), 2.5, 1.7);
        // The botling's own thinking face in small, since that is what a subagent is doing: eyes glancing together and
        // blinking now and then, three dots lighting in turn, each drone on its own beat.
        var thinking = StateColor(AgentState.Thinking);
        var shut = (now * 0.31 + drone.Seed * 0.0173) % 1 < 0.035;
        var glance = Math.Sin(now * 2.6 + drone.Seed) * 0.45;
        for (var side = -1; side <= 1; side += 2)
            ctx.DrawEllipse(new SolidColorBrush(thinking), null, new Point(side * 1 + glance, 0), 0.6, shut ? 0.1 : 0.42);
        for (var i = -1; i <= 1; i++)
        {
            var lit = 0.3 + 0.7 * Math.Max(0, Math.Sin(now * 5 + drone.Seed - (i + 1) * 0.9));
            ctx.DrawEllipse(new SolidColorBrush(thinking, lit), null, new Point(i * 0.7, 1.15), 0.2, 0.2);
        }
    }

    /// <summary>Where the face turns to look at the pointer, a few units at most, as far as the botling has noticed it.</summary>
    Vector Gaze(double hover, double near)
    {
        var toward = _pointer - new Point(Cx, EyeY + hover);
        var length = Math.Sqrt(toward.X * toward.X + toward.Y * toward.Y);
        if (near <= 0 || length < 0.01)
            return default;
        var reach = Math.Min(length / 20, 1) * near;
        return new Vector(toward.X / length * 2.5 * reach, toward.Y / length * 1.5 * reach);
    }

    /// <summary>
    /// The botling drawn in code: shell, side lights, number, visor, and the face for the emote or state, turned toward
    /// the pointer by <paramref name="gaze"/>. <paramref name="near"/> is how far it has noticed the pointer.
    /// </summary>
    void DrawBuiltIn(DrawingContext ctx, AgentState state, string? emote, double t, Vector gaze, double near)
    {
        ctx.DrawGeometry(state == AgentState.Offline ? ShellOff : _shell, ShellEdge, HeadShape);
        DrawGloss(ctx);
        DrawAccent(ctx, state, t, near);
        DrawNumber(ctx, state);
        ctx.DrawEllipse(Visor, null, new Point(Cx, VisorY), 23.5, 16.5);
        DrawVisorSheen(ctx);
        using (ctx.PushTransform(Matrix.CreateTranslation(gaze)))
        {
            if (emote == AgentSnapshot.Glitch)
                DrawGlitch(ctx);
            else if (emote is not null)
                Emotes.Draw(ctx, emote, new Point(Cx, EyeY), EyeDx, new Point(Cx, MouthY), t);
            else if (state == AgentState.Sleeping)
                DrawSleeping(ctx, t, peek: near > 0.5);
            else if (_agent.Silent)
            {
                foreach (var side in new[] { -1, 1 })
                    Line(ctx, new Point(Cx + side * EyeDx, EyeY + 1.5), 4, 0, StateColor(state), 0.35);
            }
            else
            {
                DrawEyes(ctx, state, t);
                DrawMouth(ctx, state, t);
            }
        }
        if (emote is null && state == AgentState.Sleeping)
            DrawSleepZs(ctx, t, LowPower);
    }

    static readonly Color GlitchRed = Color.Parse("#FF3B5C"), GlitchCyan = Color.Parse("#2EF2FF");
    static readonly Geometry VisorShape = new EllipseGeometry(new Rect(Cx - 23.5, VisorY - 16.5, 47, 33));

    /// <summary>
    /// A memory wiped: the face splits into red and cyan copies, torn bars cross the visor and the picture jumps, a new
    /// tear about fifteen times a second.
    /// </summary>
    void DrawGlitch(DrawingContext ctx)
    {
        var tear = new Random((int)(Environment.TickCount64 / 66) * 31 + _hue);
        using var _ = ctx.PushGeometryClip(VisorShape);
        if (tear.NextDouble() < 0.12)
        {
            // Now and then the signal drops out altogether.
            ctx.DrawGeometry(Visor, null, VisorShape);
            return;
        }
        var jump = new Vector((tear.NextDouble() - 0.5) * 5, (tear.NextDouble() - 0.5) * 2);
        foreach (var (colour, shift) in new[] { (GlitchRed, -1.8), (GlitchCyan, 1.8), (Colors.White, 0.0) })
        {
            var brush = new SolidColorBrush(colour, colour == Colors.White ? 0.85 : 0.6);
            foreach (var side in new[] { -1, 1 })
            {
                var eye = new Point(Cx + side * EyeDx, EyeY) + jump + new Vector(shift, 0);
                ctx.DrawRectangle(brush, null, new Rect(eye.X - 4.5, eye.Y - 2.5, 9, 5));
            }
            ctx.DrawRectangle(brush, null, new Rect(Cx - 6 + jump.X + shift, MouthY - 1 + jump.Y, 12, 2));
        }
        for (var i = 0; i < 4; i++)
        {
            var y = VisorY - 16 + tear.NextDouble() * 32;
            var colour = tear.Next(3) switch { 0 => GlitchRed, 1 => GlitchCyan, _ => Colors.White };
            ctx.DrawRectangle(new SolidColorBrush(colour, 0.35 + tear.NextDouble() * 0.5), null,
                new Rect(Cx - 24 + (tear.NextDouble() - 0.5) * 10, y, 48, 0.8 + tear.NextDouble() * 2.2));
        }
        for (var i = 0; i < 10; i++)
            ctx.DrawRectangle(new SolidColorBrush(Colors.White, tear.NextDouble() * 0.6), null,
                new Rect(Cx - 22 + tear.NextDouble() * 44, VisorY - 15 + tear.NextDouble() * 30, 1.5, 1.5));
    }

    static void DrawShadow(DrawingContext ctx, double hover)
    {
        var lift = Math.Clamp((6 - hover) / 14, 0, 1);
        var rx = 20 - lift * 6;
        ctx.DrawEllipse(new SolidColorBrush(Colors.Black, 0.28 - lift * 0.14), null, new Point(Cx, 80), rx, 3);
    }

    static void DrawGloss(DrawingContext ctx)
    {
        var gloss = new StreamGeometry();
        using (var g = gloss.Open())
        {
            g.BeginFigure(new Point(Cx - 20, 22), true);
            g.CubicBezierTo(new Point(Cx - 16, 12), new Point(Cx - 4, 10), new Point(Cx + 4, 11));
            g.CubicBezierTo(new Point(Cx - 6, 13), new Point(Cx - 14, 17), new Point(Cx - 20, 22));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(new SolidColorBrush(Colors.White, 0.9), null, gloss);
    }

    /// <summary>A small light on the side of the shell in the agent's own colour, so botlings tell apart at a glance.</summary>
    /// <remarks>The lights flare as the botling notices the pointer.</remarks>
    void DrawAccent(DrawingContext ctx, AgentState state, double t, double near)
    {
        var on = PoweredDown(state) ? 0.12 : 0.75 + 0.25 * Math.Sin(t * 2);
        var halo = Math.Min(1, on * 0.35 + 0.3 * near);
        var core = Math.Min(1, on + 0.5 * near);
        foreach (var x in new[] { Cx - HeadHalfWidth + 2.5, Cx + HeadHalfWidth - 2.5 })
        {
            ctx.DrawEllipse(new SolidColorBrush(_accent, halo), null, new Point(x, VisorY), 3.5 + 1.5 * near, 6 + 2 * near);
            ctx.DrawEllipse(new SolidColorBrush(_accent, core), null, new Point(x, VisorY), 1.6, 4);
        }
    }

    /// <summary>Closed, downturned eyes, or one opened a crack to <paramref name="peek"/> at the pointer.</summary>
    static void DrawSleeping(DrawingContext ctx, double t, bool peek)
    {
        var color = StateColor(AgentState.Sleeping);
        var breathe = 0.6 + 0.2 * Math.Sin(t * 0.35);
        foreach (var side in new[] { -1, 1 })
        {
            var c = new Point(Cx + side * EyeDx, EyeY + 1);
            if (peek && side == 1)
            {
                Dome(ctx, c + new Vector(0, -1.5), 4.5, 2.6, color, 0.9);
                continue;
            }
            var lid = new StreamGeometry();
            using (var g = lid.Open())
            {
                g.BeginFigure(new Point(c.X - 5, c.Y - 1), false);
                g.QuadraticBezierTo(new Point(c.X, c.Y + 4), new Point(c.X + 5, c.Y - 1));
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25 * breathe), 5, lineCap: PenLineCap.Round), lid);
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, breathe), 1.8, lineCap: PenLineCap.Round), lid);
        }
        ctx.DrawEllipse(new SolidColorBrush(color, 0.5 * breathe), null, new Point(Cx, MouthY), 1.6, 1.3);
    }

    /// <summary>The z's drifting up off the head, or a single Z when it holds still.</summary>
    static void DrawSleepZs(DrawingContext ctx, double t, bool still)
    {
        if (still)
        {
            DrawZ(ctx, "Z", new Point(Cx + 17, HeadTop - 6), 16, 1);
            return;
        }

        for (var i = 0; i < 3; i++)
        {
            var rise = (t * 0.12 + i / 3.0) % 1;
            var size = 9 + rise * 7;
            var at = new Point(Cx + 16 + rise * 9, HeadTop + 12 - rise * 22);
            DrawZ(ctx, "z", at, size, Math.Sin(rise * Math.PI));
        }
    }

    /// <summary>The area of the botling an outfit covers: everything above the name.</summary>
    static readonly Rect OutfitCanvas = new(0, 0, W, 84);

    static readonly RenderOptions Smooth = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };

    /// <summary>
    /// The outfit over the botling, in the agent's colour. Drawn with high-quality scaling, since the picture is larger
    /// than the botling and moves by fractions of a pixel as it hovers; cheaper scaling shimmers.
    /// </summary>
    void DrawOutfit(DrawingContext ctx, OutfitArt outfit, AgentState state)
    {
        if (outfit.Dressed(state == AgentState.Offline ? null : _accent) is not { } picture)
            return;
        using (ctx.PushRenderOptions(Smooth))
            ctx.DrawImage(picture, OutfitCanvas);
    }

    static readonly Color ZColor = Color.Parse("#DCD8FF");

    /// <summary>A bright letter with a dark outline, so it reads over any desktop.</summary>
    static void DrawZ(DrawingContext ctx, string text, Point at, double size, double alpha)
    {
        var geo = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NumberFace, size, Brushes.White)
            .BuildGeometry(at);
        if (geo is null)
            return;
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(0x14, 0x17, 0x1C), 0.85 * alpha), 3, lineJoin: PenLineJoin.Round), geo);
        ctx.DrawGeometry(new SolidColorBrush(ZColor, alpha), null, geo);
    }

    void DrawNumber(DrawingContext ctx, AgentState state)
    {
        if (_agent.Number is not { } number)
            return;
        var ink = state == AgentState.Offline ? Color.Parse("#6E747B") : _numberInk;
        var glyphs = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, NumberFace, 15, Brushes.White).BuildGeometry(default);
        if (glyphs is null)
            return;
        // Centred on its ink rather than its line box, in the middle of the forehead above the visor.
        var bounds = glyphs.Bounds;
        glyphs.Transform = new TranslateTransform(Cx - bounds.Center.X, 21 - bounds.Center.Y);
        ctx.DrawGeometry(new SolidColorBrush(ink), null, glyphs);
    }

    static void DrawVisorSheen(DrawingContext ctx)
    {
        var sheen = new StreamGeometry();
        using (var g = sheen.Open())
        {
            g.BeginFigure(new Point(Cx - 17, VisorY - 9), false);
            g.QuadraticBezierTo(new Point(Cx - 6, VisorY - 15), new Point(Cx + 8, VisorY - 14));
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Colors.White, 0.18), 2, lineCap: PenLineCap.Round), sheen);
    }

    static void DrawEyes(DrawingContext ctx, AgentState state, double t)
    {
        if (state == AgentState.Offline)
            return;

        var color = StateColor(state);
        var blink = state is AgentState.Thinking or AgentState.NeedsYou or AgentState.WaitingAgent
            or AgentState.WaitingPr or AgentState.WaitingTask && t % 4.3 < 0.14;

        for (var side = -1; side <= 1; side += 2)
        {
            var c = new Point(Cx + side * EyeDx, EyeY);
            switch (state)
            {
                case AgentState.Thinking:
                    // Eyes glance together while the gaze drifts.
                    var look = new Vector(Math.Sin(t * 2.6) * 3, -0.5);
                    Oval(ctx, c + look, 5.5, blink ? 0.8 : 3.4, color, 1);
                    break;

                case AgentState.NeedsYou:
                    // Open eyes with the cheeks pushing up from below: a smile in the eyes, eager to be seen.
                    var pulse = 0.85 + 0.15 * Math.Sin(t * 2.2);
                    var lifted = c + new Vector(0, -1.5);
                    Oval(ctx, lifted, 6, blink ? 0.8 : 5.5, color, pulse);
                    if (!blink)
                        ctx.DrawEllipse(Visor, null, lifted + new Vector(0, 7.5), 9, 4.5);
                    break;

                case AgentState.WaitingAgent:
                case AgentState.WaitingPr:
                case AgentState.WaitingTask:
                    // Lids half down, looking up and aside: patiently watching for something.
                    var glow = 0.6 + 0.4 * Math.Sin(t * 1.5);
                    Dome(ctx, c + new Vector(side * 0.5 + 1.5, -1), 5.5, blink ? 0.8 : 3.6, color, glow);
                    break;

                case AgentState.Done:
                    Arc(ctx, c, 5.5, 4, color, 1);
                    break;

                case AgentState.Idle:
                    Line(ctx, c + new Vector(0, 1.5), 4, 0, color, 0.3);
                    break;
            }
        }
    }

    static void DrawMouth(DrawingContext ctx, AgentState state, double t)
    {
        if (state == AgentState.Offline)
            return;

        var color = StateColor(state);
        var c = new Point(Cx, MouthY);
        switch (state)
        {
            case AgentState.Thinking:
                // Three dots lighting in turn, like someone typing.
                for (var i = -1; i <= 1; i++)
                {
                    var lit = 0.3 + 0.7 * Math.Max(0, Math.Sin(t * 5 - (i + 1) * 0.9));
                    Dot(ctx, c + new Vector(i * 4.5, 0), 1.4, color, lit);
                }
                break;

            case AgentState.NeedsYou:
                // An open grin: flat top, round bottom.
                var grin = new StreamGeometry();
                using (var g = grin.Open())
                {
                    g.BeginFigure(new Point(c.X - 6, c.Y - 2), true);
                    g.LineTo(new Point(c.X + 6, c.Y - 2));
                    g.CubicBezierTo(new Point(c.X + 5.5, c.Y + 4.5), new Point(c.X - 5.5, c.Y + 4.5), new Point(c.X - 6, c.Y - 2));
                    g.EndFigure(true);
                }
                ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25), 4, lineJoin: PenLineJoin.Round), grin);
                ctx.DrawGeometry(new SolidColorBrush(color, 0.9), null, grin);
                break;

            case AgentState.WaitingAgent:
            case AgentState.WaitingPr:
            case AgentState.WaitingTask:
                // A flat line pushed to one side: mild impatience.
                Line(ctx, c + new Vector(2, 0), 4.5, Math.Sin(t * 0.8) * 0.6, color, 0.85);
                break;

            case AgentState.Done:
                var smile = new StreamGeometry();
                using (var g = smile.Open())
                {
                    g.BeginFigure(new Point(c.X - 6, c.Y - 1.5), false);
                    g.QuadraticBezierTo(new Point(c.X, c.Y + 4), new Point(c.X + 6, c.Y - 1.5));
                }
                ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25), 5, lineCap: PenLineCap.Round), smile);
                ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color), 1.8, lineCap: PenLineCap.Round), smile);
                break;

        }
    }

    static void Dot(DrawingContext ctx, Point c, double r, Color color, double alpha)
    {
        ctx.DrawEllipse(new SolidColorBrush(color, 0.3 * alpha), null, c, r + 1.8, r + 1.8);
        ctx.DrawEllipse(new SolidColorBrush(color, alpha), null, c, r, r);
    }

    internal static void Line(DrawingContext ctx, Point c, double half, double tilt, Color color, double alpha)
    {
        var a = c + new Vector(-half, -tilt);
        var b = c + new Vector(half, tilt);
        ctx.DrawLine(new Pen(new SolidColorBrush(color, 0.25 * alpha), 5, lineCap: PenLineCap.Round), a, b);
        ctx.DrawLine(new Pen(new SolidColorBrush(color, alpha), 1.8, lineCap: PenLineCap.Round), a, b);
    }

    internal static void Oval(DrawingContext ctx, Point c, double rx, double ry, Color color, double alpha)
    {
        ctx.DrawEllipse(new SolidColorBrush(color, 0.18 * alpha), null, c, rx + 4, ry + 4);
        ctx.DrawEllipse(new SolidColorBrush(color, 0.35 * alpha), null, c, rx + 1.8, ry + 1.8);
        ctx.DrawEllipse(new SolidColorBrush(color, alpha), null, c, rx, ry);
        ctx.DrawEllipse(new SolidColorBrush(Colors.White, 0.55 * alpha), null, c, rx * 0.45, Math.Max(ry * 0.45, 0.4));
    }

    /// <summary>The lower half of an oval: an eye with its lid half closed.</summary>
    static void Dome(DrawingContext ctx, Point c, double rx, double ry, Color color, double alpha)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X - rx, c.Y), true);
            g.ArcTo(new Point(c.X + rx, c.Y), new Size(rx, ry), 0, false, SweepDirection.CounterClockwise);
            g.EndFigure(true);
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25 * alpha), 5, lineJoin: PenLineJoin.Round), geo);
        ctx.DrawGeometry(new SolidColorBrush(color, alpha), null, geo);
    }

    /// <summary>An upturned arc: the happy eye.</summary>
    internal static void Arc(DrawingContext ctx, Point c, double rx, double ry, Color color, double alpha)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(c.X - rx, c.Y + ry / 2), false);
            g.QuadraticBezierTo(new Point(c.X, c.Y - ry * 1.6), new Point(c.X + rx, c.Y + ry / 2));
        }
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, 0.25 * alpha), 7, lineCap: PenLineCap.Round), geo);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color, alpha), 3, lineCap: PenLineCap.Round), geo);
    }

    static Geometry Egg()
    {
        var geo = new StreamGeometry();
        using var g = geo.Open();
        double l = Cx - HeadHalfWidth, r = Cx + HeadHalfWidth, mid = 38;
        g.BeginFigure(new Point(Cx, HeadTop), true);
        g.CubicBezierTo(new Point(Cx + 20, HeadTop), new Point(r, 20), new Point(r, mid));
        g.CubicBezierTo(new Point(r, 58), new Point(Cx + 17, HeadBottom), new Point(Cx, HeadBottom));
        g.CubicBezierTo(new Point(Cx - 17, HeadBottom), new Point(l, 58), new Point(l, mid));
        g.CubicBezierTo(new Point(l, 20), new Point(Cx - 20, HeadTop), new Point(Cx, HeadTop));
        g.EndFigure(true);
        return geo;
    }

    static readonly IBrush ShellWhite = Vertical("#FFFFFF", "#EEF1F5", "#CDD3DA");

    /// <summary>
    /// A soft pastel shell in the agent's hue, with a brighter side light in the same hue; or a white shell, whose side
    /// lights are steel blue so they still show against it.
    /// </summary>
    void Tint(int hue, bool white)
    {
        _hue = hue;
        if (white)
        {
            _accent = Color.Parse("#8FB0CF");
            _numberInk = Color.Parse("#6A7684");
            _shell = ShellWhite;
            return;
        }
        _accent = new HslColor(1, hue, 0.75, 0.6).ToRgb();
        _numberInk = new HslColor(1, hue, 0.45, 0.42).ToRgb();
        _shell = Vertical(
            new HslColor(1, hue, 0.6, 0.92).ToRgb(),
            new HslColor(1, hue, 0.45, 0.77).ToRgb(),
            new HslColor(1, hue, 0.32, 0.58).ToRgb());
    }

    static LinearGradientBrush Vertical(string top, string middle, string bottom) =>
        Vertical(Color.Parse(top), Color.Parse(middle), Color.Parse(bottom));

    static LinearGradientBrush Vertical(Color top, Color middle, Color bottom) => new()
    {
        StartPoint = new RelativePoint(0.3, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0.7, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(top, 0),
            new GradientStop(middle, 0.55),
            new GradientStop(bottom, 1),
        },
    };

    static void DrawLabel(DrawingContext ctx, string text, double y, double size, IBrush brush)
    {
        if (text.Length > 14)
            text = text[..13] + "…";
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, brush);
        var w = Math.Min(ft.Width + 10, W);
        ctx.DrawRectangle(Pill, null, new Rect(Cx - w / 2, y, w, ft.Height + 2), 7, 7);
        ctx.DrawText(ft, new Point(Cx - ft.Width / 2, y + 1));
    }

    /// <summary>
    /// The state's detail, wrapped to at most three lines so an agent's sentence stays readable. The botling's height
    /// always leaves room for all three, so a longer detail never moves the strip.
    /// </summary>
    static void DrawDetail(DrawingContext ctx, string text, double y, IBrush brush)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, 10, brush)
        {
            MaxTextWidth = W - 10,
            MaxLineCount = 3,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
        };
        var w = Math.Min(ft.WidthIncludingTrailingWhitespace + 10, W);
        ctx.DrawRectangle(Pill, null, new Rect(Cx - w / 2, y, w, ft.Height + 2), 7, 7);
        ctx.DrawText(ft, new Point(Cx - (W - 10) / 2, y + 1));
    }

    static string? Badge(AgentState state) => state switch
    {
        AgentState.Thinking => "thinking",
        AgentState.NeedsYou => "needs you",
        AgentState.WaitingAgent => "waiting",
        AgentState.WaitingPr => "PR",
        AgentState.WaitingTask => "waiting",
        AgentState.Done => "done",
        AgentState.Sleeping => "asleep",
        AgentState.Offline => "offline",
        _ => null,
    };

    static Color StateColor(AgentState state) => state switch
    {
        AgentState.Thinking => Color.Parse("#5CC8FF"),
        AgentState.NeedsYou => Color.Parse("#FF8A70"),
        AgentState.WaitingAgent or AgentState.WaitingPr or AgentState.WaitingTask => Color.Parse("#FFC23D"),
        AgentState.Done => Color.Parse("#4DF0A0"),
        AgentState.Idle => Color.Parse("#7FB4D9"),
        AgentState.Sleeping => Color.Parse("#A9A3FF"),
        _ => Color.Parse("#7A828C"),
    };

    void UpdateTip()
    {
        var a = _agent;
        ToolTip.SetTip(this, $"{a.Name} on {a.Host}\n{a.State}{(a.Detail is null ? "" : $": {a.Detail}")}\nsince {a.Since:HH:mm}");
    }
}
