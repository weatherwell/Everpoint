using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace Everpoint.App.Controls;

/// <summary>
/// Guitar neck drawn in three layers:
/// <list type="number">
/// <item><b>Neck</b> – <see cref="NeckImage"/> (a photo without strings) or, without one, a drawn dark neck.</item>
/// <item><b>Strings</b> – always lines, so they can light up (sounding length; later bends/vibrato).</item>
/// <item><b>Dots</b> – translucent "glass" circles for the highlighted notes.</item>
/// </list>
/// All positions come from <see cref="Geometry"/>, which is measured on the picture, so the clickable
/// layer matches it exactly, including the taper (strings fan out towards the body).
/// String index 0 is the lowest string, drawn at the bottom like in tabs.
/// Clicking executes <see cref="FretClickedCommand"/> with a (stringIndex, fret) tuple.
/// </summary>
public sealed class FretboardView : Control
{
    public static readonly StyledProperty<int> StringCountProperty =
        AvaloniaProperty.Register<FretboardView, int>(nameof(StringCount), 6);

    public static readonly StyledProperty<IReadOnlyList<FretDot>?> DotsProperty =
        AvaloniaProperty.Register<FretboardView, IReadOnlyList<FretDot>?>(nameof(Dots));

    public static readonly StyledProperty<ICommand?> FretClickedCommandProperty =
        AvaloniaProperty.Register<FretboardView, ICommand?>(nameof(FretClickedCommand));

    public static readonly StyledProperty<IImage?> NeckImageProperty =
        AvaloniaProperty.Register<FretboardView, IImage?>(nameof(NeckImage));

    public static readonly StyledProperty<NeckGeometry> GeometryProperty =
        AvaloniaProperty.Register<FretboardView, NeckGeometry>(nameof(Geometry), NeckGeometry.Procedural(15));

    /// <summary>How much to stretch the picture vertically (1 = keep its proportions).</summary>
    public static readonly StyledProperty<double> VerticalStretchProperty =
        AvaloniaProperty.Register<FretboardView, double>(nameof(VerticalStretch), 1.0);

    /// <summary>How many frets to show (the rest of the picture is cropped off and the neck is enlarged to fill the width).</summary>
    /// <summary>Upside down: the low E string on top (as you look down at your own guitar). Text stays upright.</summary>
    public static readonly StyledProperty<bool> FlippedProperty =
        AvaloniaProperty.Register<FretboardView, bool>(nameof(Flipped));

    /// <summary>
    /// The narrowest fret (the last one shown) never gets thinner than this, so a finger still finds it:
    /// on a narrow screen the neck keeps this size and scrolls sideways. 0 = no limit.
    /// </summary>
    public static readonly StyledProperty<double> MinFretWidthProperty =
        AvaloniaProperty.Register<FretboardView, double>(nameof(MinFretWidth));

    /// <summary>Width to fill when the neck sits in a sideways scroller (which offers endless width).</summary>
    public static readonly StyledProperty<double> ViewportWidthProperty =
        AvaloniaProperty.Register<FretboardView, double>(nameof(ViewportWidth), double.NaN);

    public static readonly StyledProperty<int> VisibleFretsProperty =
        AvaloniaProperty.Register<FretboardView, int>(nameof(VisibleFrets), 24);

    /// <summary>Dot colours by scale degree 1…7.</summary>
    public static readonly StyledProperty<IReadOnlyList<Color>?> DotColorsProperty =
        AvaloniaProperty.Register<FretboardView, IReadOnlyList<Color>?>(nameof(DotColors));

    public static readonly StyledProperty<SoundingString?> SoundingProperty =
        AvaloniaProperty.Register<FretboardView, SoundingString?>(nameof(Sounding));

    /// <summary>
    /// Open strings are not dots on the nut. The open notes of the tuning are written left of the nut
    /// (coloured when they belong to what is shown), and a plucked open string lights up along its whole length
    /// in its degree colour.
    /// </summary>
    public static readonly StyledProperty<bool> ColoredStringsProperty =
        AvaloniaProperty.Register<FretboardView, bool>(nameof(ColoredStrings), true);

    /// <summary>Note names of the open strings, low string first (for the labels left of the nut).</summary>
    public static readonly StyledProperty<IReadOnlyList<string>?> OpenStringNamesProperty =
        AvaloniaProperty.Register<FretboardView, IReadOnlyList<string>?>(nameof(OpenStringNames));

    /// <summary>Nothing written in the dots: plain dots.</summary>
    public static readonly StyledProperty<bool> ShowsDotLabelsProperty =
        AvaloniaProperty.Register<FretboardView, bool>(nameof(ShowsDotLabels), true);

    /// <summary>
    /// The neck alone, as a picture of a real one (the stage): the whole of it, edge to edge, with no fret numbers and no
    /// names of the open strings.
    /// </summary>
    public static readonly StyledProperty<bool> IsBareProperty =
        AvaloniaProperty.Register<FretboardView, bool>(nameof(IsBare));

    public bool ShowsDotLabels { get => GetValue(ShowsDotLabelsProperty); set => SetValue(ShowsDotLabelsProperty, value); }
    public bool IsBare { get => GetValue(IsBareProperty); set => SetValue(IsBareProperty, value); }

    // ---- Look ----
    private double OpenZone => IsBare ? 0 : 46;   // room left of the neck for open-string dots
    private double PadRight => IsBare ? 0 : 4;
    private double PadTop => IsBare ? 0 : 6;
    private double PadBottom => IsBare ? 0 : 29;  // fret numbers
    private const double RingSeconds = 1.8;
    private static readonly int[] SingleInlays = [3, 5, 7, 9, 15, 17, 19, 21];

    private static readonly Color[] DefaultDotColors =
        new[] { "#D9463F", "#E07A35", "#D6B23A", "#3E9E5F", "#2E9FC4", "#4C63E8", "#8A55D9" }.Select(Color.Parse).ToArray();
    private static Color GlowColor => ColorTheme.Map(Color.Parse("#9DB4FF"));

    private static readonly IBrush NeckBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#17161A"), 0),
            new GradientStop(Color.Parse("#0F0E12"), 0.5),
            new GradientStop(Color.Parse("#151418"), 1),
        },
    };
    private static readonly IPen FretPen = new Pen(new SolidColorBrush(Color.Parse("#55C9CED6")), 1.6);
    private static readonly IPen NutPen = new Pen(new SolidColorBrush(Color.Parse("#B0E9E4DA")), 4);
    private static readonly IBrush InlayBrush = new SolidColorBrush(Color.Parse("#1EFFFFFF"));
    private static readonly Color NumberColor = Color.Parse("#66FFFFFF");

    private static readonly TimeSpan RingFrame = TimeSpan.FromMilliseconds(OperatingSystem.IsBrowser() ? 33 : 16);
    private static readonly TimeSpan FadeFrame = TimeSpan.FromMilliseconds(16);

    private readonly DotMotion _motion = new();
    private static double Now => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    private readonly DispatcherTimer _ringTimer;
    private DateTime _ringStart;

    static FretboardView()
    {
        AffectsRender<FretboardView>(StringCountProperty, DotsProperty, NeckImageProperty, GeometryProperty, VisibleFretsProperty, DotColorsProperty, FlippedProperty,
            ColoredStringsProperty, OpenStringNamesProperty, ShowsDotLabelsProperty, IsBareProperty);
        AffectsMeasure<FretboardView>(IsBareProperty, StringCountProperty, NeckImageProperty, VerticalStretchProperty, GeometryProperty, VisibleFretsProperty,
            MinFretWidthProperty, ViewportWidthProperty);
    }

    public FretboardView()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        // in the browser the same thread makes the sound: the glow moves 30 times a second there, enough for the eye
        _ringTimer = new DispatcherTimer(RingFrame, DispatcherPriority.Render, (_, _) =>
        {
            var moving = _motion.IsMoving(Now);
            if (!moving) _ringTimer!.Interval = RingFrame;
            if (RingLevel <= 0 && !moving) _ringTimer!.Stop();
            InvalidateVisual(); // once more at the end: everything at rest
        });
    }

    public int StringCount { get => GetValue(StringCountProperty); set => SetValue(StringCountProperty, value); }
    public IReadOnlyList<FretDot>? Dots { get => GetValue(DotsProperty); set => SetValue(DotsProperty, value); }
    public ICommand? FretClickedCommand { get => GetValue(FretClickedCommandProperty); set => SetValue(FretClickedCommandProperty, value); }
    public IImage? NeckImage { get => GetValue(NeckImageProperty); set => SetValue(NeckImageProperty, value); }
    public NeckGeometry Geometry { get => GetValue(GeometryProperty); set => SetValue(GeometryProperty, value); }
    public double VerticalStretch { get => GetValue(VerticalStretchProperty); set => SetValue(VerticalStretchProperty, value); }
    public SoundingString? Sounding { get => GetValue(SoundingProperty); set => SetValue(SoundingProperty, value); }
    public int VisibleFrets { get => GetValue(VisibleFretsProperty); set => SetValue(VisibleFretsProperty, value); }
    public double MinFretWidth { get => GetValue(MinFretWidthProperty); set => SetValue(MinFretWidthProperty, value); }
    public double ViewportWidth { get => GetValue(ViewportWidthProperty); set => SetValue(ViewportWidthProperty, value); }

    /// <summary>The least width at which the last fret is still <see cref="MinFretWidth"/> wide.</summary>
    public double MinimumWidth
    {
        get
        {
            if (MinFretWidth <= 0) return 0;
            var lines = Geometry.FretLines;
            var last = lines[FretCount] - lines[FretCount - 1];
            return last <= 0 ? 0 : OpenZone + PadRight + MinFretWidth * CropEnd / last;
        }
    }

    /// <summary>Middle of a fret's cell (0 = the open strings left of the nut), in this control's coordinates.</summary>
    public double FretCenterX(int fret) => fret <= 0 ? OpenZone / 2 : (FretX(fret - 1) + FretX(Math.Min(fret, FretCount))) / 2;
    public bool Flipped { get => GetValue(FlippedProperty); set => SetValue(FlippedProperty, value); }
    /// <summary>A plucked string glows in its note's degree colour (else white).</summary>
    /// <summary>How opaque the neck picture is: slightly see-through so the background glows show on it.</summary>
    private const double NeckOpacity = 0.85;

    private static readonly IBrush NeckTint = ColorTheme.Track(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#1CD07AD8"), 0), new GradientStop(Color.Parse("#14304AC0"), 0.45),
            new GradientStop(Color.Parse("#1C7A4BD8"), 1),
        },
    });

    private static readonly IBrush NeckShade = ColorTheme.Track(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#149DB4FF"), 0), new GradientStop(Color.Parse("#00050507"), 0.25),
            new GradientStop(Color.Parse("#00050507"), 0.7), new GradientStop(Color.Parse("#40050507"), 1),
        },
    });

    private static readonly IPen NeckRim = new Pen(ColorTheme.Track(new SolidColorBrush(Color.Parse("#309DB4FF"))), 1);

    public bool ColoredStrings { get => GetValue(ColoredStringsProperty); set => SetValue(ColoredStringsProperty, value); }
    public IReadOnlyList<string>? OpenStringNames { get => GetValue(OpenStringNamesProperty); set => SetValue(OpenStringNamesProperty, value); }

    /// <summary>Mirrors a y coordinate inside the neck when the view is flipped — every position goes through it.</summary>
    private double Mirror(double y) => Flipped ? 2 * Neck.Y + Neck.Height - y : y;
    public IReadOnlyList<Color>? DotColors { get => GetValue(DotColorsProperty); set => SetValue(DotColorsProperty, value); }

    private Color ColorFor(int degree)
    {
        var colors = DotColors is { Count: 7 } c ? c : DefaultDotColors;
        return colors[Math.Clamp(degree, 1, 7) - 1];
    }

    /// <summary>Frets actually on screen.</summary>
    private int FretCount => IsBare ? Geometry.FretCount : Math.Clamp(VisibleFrets, 1, Geometry.FretCount);

    /// <summary>
    /// Part of the picture that is shown, as a fraction of its width: everything for all frets,
    /// otherwise up to a little after the last visible fret.
    /// </summary>
    private double CropEnd
    {
        get
        {
            var lines = Geometry.FretLines;
            if (FretCount >= Geometry.FretCount) return 1;
            return lines[FretCount] + (lines[FretCount + 1] - lines[FretCount]) * 0.35;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SoundingProperty && Sounding is not null)
        {
            _ringStart = DateTime.UtcNow;
            _ringTimer.Start();
        }
        else if (change.Property == DotsProperty)
        {
            var seconds = _motion.Update(Dots, Now, animate: IsEffectivelyVisible && change.OldValue is not null);
            if (Dots?.Any(d => d.SlideFrom is not null) == true) seconds = Math.Max(seconds, DotMotion.Flight); // a flight to draw
            if (seconds <= 0) return;
            // a slow fade is drawn at the screen's full pace; a fast run's, two frames long, isn't worth it on a phone
            if (seconds >= 0.08) _ringTimer.Interval = FadeFrame;
            _ringTimer.Start();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? (double.IsNaN(ViewportWidth) ? 1200 : ViewportWidth) : availableSize.Width;
        width = Math.Max(width, MinimumWidth); // never thinner than a finger: scrolls instead
        var neckWidth = width - OpenZone - PadRight;
        var neckHeight = NeckImage is { } img
            ? neckWidth * img.Size.Height / (img.Size.Width * CropEnd) * VerticalStretch   // follow the (cropped) picture
            : StringCount * Math.Clamp(width / 22, 32, 52);
        var height = PadTop + neckHeight + PadBottom;
        if (double.IsInfinity(availableSize.Height) || height <= availableSize.Height) return new Size(width, height);
        // not enough height (a wide but low window): the whole neck gets smaller, keeping its proportions —
        // never squashed; it stays centred
        var scale = Math.Max(0.1, (availableSize.Height - PadTop - PadBottom) / neckHeight);
        return new Size(OpenZone + PadRight + neckWidth * scale, availableSize.Height);
    }

    // ---- Geometry (shared by drawing and hit-testing) ----

    private Rect Neck => new(OpenZone, PadTop, Math.Max(1, Bounds.Width - OpenZone - PadRight), Math.Max(1, Bounds.Height - PadTop - PadBottom));

    /// <summary>X of fret wire n (0 = nut).</summary>
    private double FretX(int n) => Neck.X + Neck.Width * Geometry.FretLines[Math.Clamp(n, 0, FretCount)] / CropEnd;

    /// <summary>Dot radius for a cell: as big as the string gap and the fret width allow.</summary>
    private double DotRadius(int fret, double x)
    {
        var cellWidth = fret == 0 ? OpenZone : FretX(fret) - FretX(fret - 1);
        return Math.Clamp(Math.Min(StringGapAt(x) * 0.48, cellWidth * 0.44), 8, 17);
    }

    /// <summary>
    /// Where the finger goes: right behind the fret wire, like on a fingering chart
    /// (the dot almost touches the wire). Fret 0 = left of the nut.
    /// </summary>
    private double CellX(int fret)
    {
        if (fret == 0) return OpenZone / 2;
        var wire = FretX(fret);
        var radius = DotRadius(fret, wire);
        var behindWire = wire - radius - 3;
        var cellMiddle = (FretX(fret - 1) + wire) / 2;
        return Math.Max(behindWire, cellMiddle); // never past the middle on very narrow frets
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private (double top, double bottom) RawEdgesAt(double x)
    {
        var u = Math.Clamp((x - Neck.X) / Neck.Width, 0, 1) * CropEnd; // position along the whole picture
        return (Neck.Y + Neck.Height * Lerp(Geometry.TopAtNut, Geometry.TopAtEnd, u),
                Neck.Y + Neck.Height * Lerp(Geometry.BottomAtNut, Geometry.BottomAtEnd, u));
    }

    /// <summary>Neck edges on screen (mirrored when flipped).</summary>
    private (double top, double bottom) EdgesAt(double x)
    {
        var (top, bottom) = RawEdgesAt(x);
        return Flipped ? (Mirror(bottom), Mirror(top)) : (top, bottom);
    }

    /// <summary>Y of a string at a given x (strings fan out with the neck).</summary>
    private double StringY(int stringIndex, double x)
    {
        var (top, bottom) = RawEdgesAt(x);
        var inset = (bottom - top) * Geometry.StringInset;
        var gap = (bottom - top - 2 * inset) / Math.Max(1, StringCount - 1);
        return Mirror(bottom - inset - stringIndex * gap);
    }

    private double StringGapAt(double x) => Math.Abs(StringY(0, x) - StringY(1, x));

    private double RingLevel
    {
        get
        {
            if (Sounding is null) return 0;
            var t = (DateTime.UtcNow - _ringStart).TotalSeconds;
            // a bent / vibrato note stays lit (more slowly fading) for as long as it lasts
            var length = Sounding.Techniques is not null ? Math.Max(RingSeconds, Sounding.NoteSeconds + 0.6) : RingSeconds;
            var speed = Sounding.Techniques is not null ? 2.2 * RingSeconds / length : 2.2;
            return t >= length ? 0 : Math.Exp(-t * speed) * (1 - t / length);
        }
    }

    /// <summary>
    /// How far a string is pushed sideways at the fret right now (pixels, signed), for bends and vibrato.
    /// </summary>
    private double BendOffset(int stringIndex, int fret)
    {
        if (fret == 0 || Sounding is not { Techniques: { } bent } snd || !bent.TryGetValue(stringIndex, out var technique) || !snd.Strings.Contains((stringIndex, fret)))
            return 0;
        var t = (DateTime.UtcNow - _ringStart).TotalSeconds;
        if (t > snd.NoteSeconds + 0.4) return 0;
        var gap = StringGapAt(FretX(fret));
        var push = technique.ShiftAt(t, snd.NoteSeconds) * gap * 0.4; // 0.4 of a string gap per semitone
        // Strings 4–6 are pulled towards the floor (towards the thin strings — the easier movement);
        // strings 1–3 are pushed up, towards the thick ones (1–2 have no room below; 3 goes up so that
        // the usual double bend on strings 2+3 moves both strings the same way).
        // On screen the thin strings are at the top, so: 4–6 move up (−y), 1–3 move down (+y); flipped: the opposite.
        var pushedUp = stringIndex >= StringCount - 3;
        return push * (pushedUp ? 1 : -1) * (Flipped ? -1 : 1);
    }

    // ---- Rendering ----

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width < 100 || StringCount < 1) return;
        DrawNeck(ctx);
        DrawStrings(ctx);
        DrawDots(ctx);
        DrawOpenStringNames(ctx); // the open notes are always named left of the nut
    }

    private void DrawNeck(DrawingContext ctx)
    {
        var neck = Neck;
        if (NeckImage is { } image)
        {
            using var _ = ctx.PushOpacity(NeckOpacity); // a touch see-through: the background light falls on it
            var source = new Rect(0, 0, image.Size.Width * CropEnd, image.Size.Height);
            if (Flipped)
            {
                // the picture upside down around the neck's middle line
                var cy = neck.Y + neck.Height / 2;
                using (ctx.PushTransform(Matrix.CreateTranslation(0, -cy) * Matrix.CreateScale(1, -1) * Matrix.CreateTranslation(0, cy)))
                    ctx.DrawImage(image, source, neck);
            }
            else
            {
                ctx.DrawImage(image, source, neck);
            }
            // the background's colours lie over the wood, as if the same light fell on it: pink from the left,
            // blue in the middle, violet to the right, a little deeper at the edges, and a glassy rim on top
            // only on the wood, from the nut on: the neck narrows towards the nut
            var (x0, x1) = (Math.Max(neck.X, FretX(0)), neck.Right);
            var ((t0, b0), (t1, b1)) = (EdgesAt(x0), EdgesAt(x1));
            var wood = new StreamGeometry();
            using (var g = wood.Open())
            {
                g.BeginFigure(new Point(x0, t0), true);
                g.LineTo(new Point(x1, t1));
                g.LineTo(new Point(x1, b1));
                g.LineTo(new Point(x0, b0));
                g.EndFigure(true);
            }
            ctx.DrawGeometry(NeckTint, null, wood);
            ctx.DrawGeometry(NeckShade, null, wood);
            ctx.DrawLine(NeckRim, new Point(x0, t0 + 0.5), new Point(x1, t1 + 0.5));
        }
        else
        {
            ctx.DrawRectangle(NeckBrush, null, neck, 6, 6);
            for (var f = 1; f <= FretCount; f++)
            {
                var x = (FretX(f - 1) + FretX(f)) / 2;
                var (top, bottom) = EdgesAt(x);
                var mid = (top + bottom) / 2;
                var gap = StringGapAt(x);
                if (f % 12 == 0)
                {
                    ctx.DrawEllipse(InlayBrush, null, new Point(x, mid - gap), 5, 5);
                    ctx.DrawEllipse(InlayBrush, null, new Point(x, mid + gap), 5, 5);
                }
                else if (SingleInlays.Contains(f))
                {
                    ctx.DrawEllipse(InlayBrush, null, new Point(x, mid), 5, 5);
                }
                ctx.DrawLine(FretPen, new Point(FretX(f), top), new Point(FretX(f), bottom));
            }
            var (t0, b0) = EdgesAt(FretX(0));
            ctx.DrawLine(NutPen, new Point(FretX(0), t0), new Point(FretX(0), b0));
        }

        if (!IsBare)
            for (var f = 1; f <= FretCount; f++)
                DrawText(ctx, f.ToString(CultureInfo.InvariantCulture),
                    new Point((FretX(f - 1) + FretX(f)) / 2, neck.Bottom + 15), 13.5, NumberColor, FontWeight.Normal);
    }

    private void DrawStrings(DrawingContext ctx)
    {
        var ring = RingLevel;
        var nutX = FretX(0);
        var endX = Neck.Right;
        for (var s = 0; s < StringCount; s++)
        {
            var gauge = 0.9 + (StringCount - 1 - s) * 0.38;    // low strings are thicker
            var wound = s < StringCount / 2;
            var pen = new Pen(new SolidColorBrush(wound ? Color.Parse("#C9BBA8") : Color.Parse("#D6DAE0"), 0.6), gauge);
            var yNut = StringY(s, nutX);
            var openFrom = OpenZone / 2 + 2; // the names sit left of it
            ctx.DrawLine(pen, new Point(openFrom, yNut), new Point(nutX, yNut));      // open part, left of the nut

            // a bent string is drawn bent: straight up to the fret, then pushed sideways (see DrawSoundingLength)
            var bentAt = ring > 0 && Sounding is { } b
                ? b.Strings.Where(p => p.StringIndex == s && BendOffset(s, p.Fret) != 0).Select(p => (int?)p.Fret).FirstOrDefault()
                : null;
            if (bentAt is { } f2)
            {
                // pushed at the fret: the string makes a "V" — from the nut to the finger, and from the finger to the bridge
                var xf = FretX(f2);
                var pushed = new Point(xf, StringY(s, xf) + BendOffset(s, f2));
                ctx.DrawLine(pen, new Point(nutX, yNut), pushed);
                ctx.DrawLine(pen, pushed, new Point(endX, StringY(s, endX)));
            }
            else
            {
                ctx.DrawLine(pen, new Point(nutX, yNut), new Point(endX, StringY(s, endX)));
            }

            if (ring > 0 && Sounding is { } snd)
                foreach (var (stringIndex, fret) in snd.Strings)
                    if (stringIndex == s && fret <= FretCount)
                        DrawSoundingLength(ctx, s, fret, gauge, ring);
        }
    }

    /// <summary>Lights up the part of the string that vibrates: from the pressed fret to the bridge side.</summary>
    private void DrawSoundingLength(DrawingContext ctx, int stringIndex, int fret, double gauge, double level)
    {
        // an open string in the "whole string" mode: lit from its name to the bridge, in its degree colour
        // an open string lights up from its name to the bridge; with coloured strings, in its note's degree colour
        var openLine = fret == 0;
        var dot = ColoredStrings ? DotAt(stringIndex, fret) : null;
        var glow = dot is not null ? ColorFor(dot.Degree) : GlowColor;
        var core = dot is not null ? Lighter(ColorFor(dot.Degree)) : Colors.White;
        var colored = dot is not null;
        var x0 = openLine ? OpenZone / 2 + 2 : FretX(fret);
        var x1 = Neck.Right;
        var y0 = StringY(stringIndex, x0);
        var y1 = StringY(stringIndex, x1);
        var t = (DateTime.UtcNow - _ringStart).TotalSeconds;
        var amplitude = Math.Min(StringGapAt(x0) * 0.14, 5) * level;
        var push = BendOffset(stringIndex, fret); // sideways push at the fret, nothing at the bridge

        // Standing wave: sin(πu) envelope, oscillating over time.
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            const int segments = 60;
            var phase = Math.Sin(t * 55);
            g.BeginFigure(new Point(x0, y0 + push), false);
            for (var i = 1; i <= segments; i++)
            {
                var u = i / (double)segments;
                g.LineTo(new Point(Lerp(x0, x1, u), Lerp(y0, y1, u) + push * (1 - u) + Math.Sin(Math.PI * u) * amplitude * phase));
            }
            g.EndFigure(false);
        }

        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(glow, (colored ? 0.3 : 0.18) * level), gauge + 10, lineCap: PenLineCap.Round), geometry);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(glow, (colored ? 0.55 : 0.35) * level), gauge + 4, lineCap: PenLineCap.Round), geometry);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(core, 0.85 * level), gauge + 0.6, lineCap: PenLineCap.Round), geometry);
    }

    private FretDot? DotAt(int stringIndex, int fret) => Dots?.FirstOrDefault(d => d.StringIndex == stringIndex && d.Fret == fret && !d.IsGhost)
                                                         ?? Dots?.FirstOrDefault(d => d.StringIndex == stringIndex && d.Fret == fret);

    /// <summary>The colour as light through glass: a little more saturated and brighter.</summary>
    private static Color Vivid(Color c)
    {
        var hsv = c.ToHsv();
        return new HsvColor(1, hsv.H, Math.Min(1, hsv.S * 1.15), Math.Min(1, hsv.V * 1.18)).ToRgb();
    }

    private static Color Lighter(Color c) => Color.FromRgb((byte)((c.R + 255) / 2), (byte)((c.G + 255) / 2), (byte)((c.B + 255) / 2));

    /// <summary>
    /// The tuning's open notes left of the nut: in the degree colour when the open string belongs to what is shown
    /// (or is in the step being played), otherwise faint — names of strings, not places to press.
    /// </summary>
    private void DrawOpenStringNames(DrawingContext ctx)
    {
        if (OpenStringNames is not { } names || IsBare) return;
        var now = Now;
        var x = OpenZone / 2 - 9;
        for (var s = 0; s < StringCount && s < names.Count; s++)
        {
            var y = StringY(s, FretX(0));
            var faint = Color.FromArgb(89, 255, 255, 255);
            var shown = _motion.At(s, 0);
            if (shown is not null && shown.IsMoving(now))
            {
                var level = shown.Level(now);
                using (ctx.PushOpacity(1 - level)) DrawText(ctx, names[s], new Point(x, y), 15, faint, FontWeight.SemiBold);
                using (ctx.PushOpacity(level)) DrawText(ctx, names[s], new Point(x, y), 15, ColorFor(shown.Dot.Degree), FontWeight.SemiBold);
                continue;
            }
            var color = shown is null or { IsLeaving: true } ? faint
                : ColorFor(shown.Dot.Degree) is var c && shown.Dot.IsGhost ? Color.FromArgb(115, c.R, c.G, c.B) : c;
            DrawText(ctx, names[s], new Point(x, y), 15, color, FontWeight.SemiBold);
        }
    }

    private void DrawDots(DrawingContext ctx)
    {
        var now = Now;
        _motion.Tidy(now);
        foreach (var shown in _motion.Dots)
        {
            var dot = shown.Dot;
            if (dot.StringIndex >= StringCount || dot.Fret > FretCount) continue;
            if (dot.Fret == 0) continue; // shown as the coloured string name instead
            var x = CellX(dot.Fret);
            if (shown.IsFlying(now) && shown.FlyFrom is { } from && from <= FretCount)
            {
                // a slide: in flight along the string, a short streak behind it
                var start = CellX(from);
                x = Lerp(start, x, shown.Flown(now));
                var y = StringY(dot.StringIndex, x);
                var r = DotRadius(dot.Fret, x);
                var trail = new Point(Lerp(start, x, 0.45), StringY(dot.StringIndex, Lerp(start, x, 0.45)));
                var vivid = Vivid(ColorFor(dot.Degree));
                ctx.DrawLine(new Pen(new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(trail, RelativeUnit.Absolute),
                    EndPoint = new RelativePoint(new Point(x, y), RelativeUnit.Absolute),
                    GradientStops = { new GradientStop(Color.FromArgb(0, vivid.R, vivid.G, vivid.B), 0), new GradientStop(Color.FromArgb(150, vivid.R, vivid.G, vivid.B), 1) },
                }, r * 1.1, lineCap: PenLineCap.Round), trail, new Point(x, y));
                DrawDot(ctx, dot, new Point(x, y), r, ColorFor(dot.Degree), ghost: false);
                continue;
            }
            if (!shown.IsLeaving) shown.Offset = BendOffset(dot.StringIndex, dot.Fret); // the finger moves with the bend
            var c = new Point(x, StringY(dot.StringIndex, x) + shown.Offset);
            var radius = DotRadius(dot.Fret, x);
            if (!shown.IsMoving(now))
            {
                DrawDot(ctx, dot, c, radius, ColorFor(dot.Degree), dot.IsGhost);
                continue;
            }
            // coming or going: the dot in full, as opaque as it is there so far
            var scale = shown.Scale(now);
            using (ctx.PushOpacity(shown.Level(now)))
            using (ctx.PushTransform(Matrix.CreateTranslation(-c.X, -c.Y) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(c.X, c.Y)))
                DrawDot(ctx, dot, c, radius, Blend(ColorFor(shown.FromDegree), ColorFor(dot.Degree), shown.Progress(now)), ghost: false);
        }
    }

    private static Color Blend(Color a, Color b, double t) =>
        Color.FromRgb((byte)Lerp(a.R, b.R, t), (byte)Lerp(a.G, b.G, t), (byte)Lerp(a.B, b.B, t));

    private void DrawDot(DrawingContext ctx, FretDot dot, Point c, double radius, Color color, bool ghost)
    {
        var fade = ghost ? DotMotion.Ghost : 1.0;
        // A piece of the same glass as the panels, tinted: a soft glow around it, see-through colour with a diagonal
        // sheen, the light gathering softly along its inside edge and on top. No outline.
        var vivid = Vivid(color);
        Color V(byte alpha) => Color.FromArgb((byte)(alpha * fade), vivid.R, vivid.G, vivid.B);
        Color W(byte alpha) => Color.FromArgb((byte)(alpha * fade), 255, 255, 255);

        ctx.DrawEllipse(new RadialGradientBrush
        {
            GradientStops = { new GradientStop(V(0), 0.518), new GradientStop(V(110), 0.53), new GradientStop(V(38), 0.72), new GradientStop(V(0), 1) },
        }, null, c, radius * 1.9, radius * 1.9);

        // the tinted glass: bright at the top left, deeper towards the bottom right
        ctx.DrawEllipse(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.1, 0.05, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.9, 0.95, RelativeUnit.Relative),
            GradientStops = { new GradientStop(V(220), 0), new GradientStop(V(145), 0.5), new GradientStop(V(95), 1) },
        }, null, c, radius, radius);

        // the panels' soft inner glow, along the edge
        ctx.DrawEllipse(new RadialGradientBrush
        {
            GradientStops = { new GradientStop(V(0), 0.5), new GradientStop(V(50), 0.8), new GradientStop(V(95), 1) },
        }, null, c, radius, radius);

        // and their sheen
        ctx.DrawEllipse(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.2, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.6, 0.75, RelativeUnit.Relative),
            GradientStops = { new GradientStop(W(70), 0), new GradientStop(W(16), 0.4), new GradientStop(W(0), 0.8) },
        }, null, c, radius, radius);

        var size = radius * (dot.Label.Length > 2 ? 0.72 : 0.9);
        if (ShowsDotLabels && !ghost) DrawDotText(ctx, dot.Label, new Point(c.X, c.Y + 0.9), size, Color.FromArgb(120, 0, 0, 0));
        if (ShowsDotLabels) DrawDotText(ctx, dot.Label, c, size, ghost ? Color.FromArgb(115, 255, 255, 255) : Colors.White);

        // the finger that holds it: a small dark badge on its upper right
        if (dot.Finger.Length == 0) return;
        var r = Math.Max(7.5, radius * 0.62);
        var badge = new Point(c.X + radius * 0.85, c.Y - radius * 0.85);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(235 * fade), 14, 16, 24)), new Pen(new SolidColorBrush(W(150)), 1), badge, r, r);
        DrawText(ctx, dot.Finger, badge, r * 1.3, Color.FromArgb((byte)(255 * fade), 255, 255, 255), FontWeight.SemiBold);
    }

    private static void DrawDotText(DrawingContext ctx, string text, Point center, double size, Color color) =>
        DrawText(ctx, text, center, size, color, FontWeight.Bold);

    private static void DrawText(DrawingContext ctx, string text, Point center, double size, Color color, FontWeight weight) =>
        Labels.DrawCentered(ctx, Labels.Get(text, Math.Round(size, 1), weight, Labels.Brush(color)), center);

    // ---- Input: the inverse of the drawing maths ----

    /// <summary>String and fret under a point, or null if it's off the neck.</summary>
    public (int stringIndex, int fret)? HitTest(Point p)
    {
        if (p.X < 0 || p.X > Neck.Right) return null;

        var fret = 0;
        if (p.X > FretX(0))
        {
            fret = 1;
            while (fret < FretCount && p.X > FretX(fret)) fret++;
        }

        var best = -1;
        var bestDistance = double.MaxValue;
        for (var s = 0; s < StringCount; s++)
        {
            var d = Math.Abs(p.Y - StringY(s, p.X));
            if (d < bestDistance) (best, bestDistance) = (s, d);
        }
        return bestDistance <= StringGapAt(p.X) * 0.75 ? (best, fret) : null;
    }

    /// <summary>Right-click on the neck: the window shows the "build from this note" menu.</summary>
    public event EventHandler<FretMenuRequestedEventArgs>? FretMenuRequested;

    private (int stringIndex, int fret)? _touchHit;
    private Point _touchStart;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (HitTest(e.GetPosition(this)) is not { } hit) return;

        if (e.Pointer.Type == PointerType.Touch)
        {
            // a finger may be starting to swipe the neck sideways: decide when it lifts
            _touchHit = hit;
            _touchStart = e.GetPosition(this);
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (point.Properties.IsRightButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Control)) // ctrl-click = right-click on a Mac
        {
            FretMenuRequested?.Invoke(this, new FretMenuRequestedEventArgs(hit.stringIndex, hit.fret));
            e.Handled = true;
            return;
        }

        if (FretClickedCommand?.CanExecute(hit) == true)
            FretClickedCommand.Execute(hit);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_touchHit is not { } hit || e.Pointer.Type != PointerType.Touch) return;
        _touchHit = null;
        var moved = e.GetPosition(this) - _touchStart;
        if (Math.Abs(moved.X) + Math.Abs(moved.Y) > 12) return; // it was a swipe
        if (FretClickedCommand?.CanExecute(hit) == true)
            FretClickedCommand.Execute(hit);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _touchHit = null; // the scroller took the finger over
    }
}
