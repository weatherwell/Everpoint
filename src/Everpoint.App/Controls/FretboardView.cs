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
/// <item><b>Neck</b> – <see cref="NeckImage"/> if set (a photo of a dark fretboard <i>without strings</i>),
///   otherwise a procedural dark neck with frets and inlays.</item>
/// <item><b>Strings</b> – always drawn as lines so they can light up (sounding length, later bends/vibrato).</item>
/// <item><b>Dots</b> – translucent "glass" circles for the highlighted notes.</item>
/// </list>
/// String index 0 is the lowest string and is drawn at the bottom, like in tabs.
/// Clicking a cell executes <see cref="FretClickedCommand"/> with a (stringIndex, fret) tuple.
/// </summary>
public sealed class FretboardView : Control
{
    public static readonly StyledProperty<int> StringCountProperty =
        AvaloniaProperty.Register<FretboardView, int>(nameof(StringCount), 6);

    public static readonly StyledProperty<int> FretCountProperty =
        AvaloniaProperty.Register<FretboardView, int>(nameof(FretCount), 15);

    public static readonly StyledProperty<IReadOnlyList<FretDot>?> DotsProperty =
        AvaloniaProperty.Register<FretboardView, IReadOnlyList<FretDot>?>(nameof(Dots));

    public static readonly StyledProperty<ICommand?> FretClickedCommandProperty =
        AvaloniaProperty.Register<FretboardView, ICommand?>(nameof(FretClickedCommand));

    /// <summary>Optional neck artwork. Left edge = nut, right edge = end of the last fret's cell.</summary>
    public static readonly StyledProperty<IImage?> NeckImageProperty =
        AvaloniaProperty.Register<FretboardView, IImage?>(nameof(NeckImage));

    /// <summary>
    /// Optional fret-wire positions measured on <see cref="NeckImage"/>, as fractions of its width
    /// (FretCount values, fret 1 … last). Null = real-guitar spacing (each fret 2^(1/12) narrower).
    /// </summary>
    public static readonly StyledProperty<IReadOnlyList<double>?> FretPositionsProperty =
        AvaloniaProperty.Register<FretboardView, IReadOnlyList<double>?>(nameof(FretPositions));

    public static readonly StyledProperty<SoundingString?> SoundingProperty =
        AvaloniaProperty.Register<FretboardView, SoundingString?>(nameof(Sounding));

    // ---- Look ----
    private const double NutZone = 52;   // room left of the nut for open-string dots
    private const double PadRight = 8;
    private const double PadTop = 10;
    private const double PadBottom = 30; // fret numbers
    private const double RingSeconds = 1.8;
    private static readonly int[] SingleInlays = [3, 5, 7, 9, 15, 17, 19, 21];

    private static readonly Color RootColor = Color.Parse("#FFB37A");
    private static readonly Color NoteColor = Color.Parse("#7FA2FF");
    private static readonly Color GlowColor = Color.Parse("#9DB4FF");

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
    private static readonly IPen NeckEdgePen = new Pen(new SolidColorBrush(Color.Parse("#22FFFFFF")), 1);
    private static readonly IPen FretPen = new Pen(new SolidColorBrush(Color.Parse("#55C9CED6")), 1.6);
    private static readonly IPen NutPen = new Pen(new SolidColorBrush(Color.Parse("#B0E9E4DA")), 4);
    private static readonly IBrush InlayBrush = new SolidColorBrush(Color.Parse("#1EFFFFFF"));
    private static readonly IBrush NumberBrush = new SolidColorBrush(Color.Parse("#66FFFFFF"));
    private static readonly Typeface LabelFont = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    private readonly DispatcherTimer _ringTimer;
    private DateTime _ringStart;

    static FretboardView()
    {
        AffectsRender<FretboardView>(StringCountProperty, FretCountProperty, DotsProperty, NeckImageProperty, FretPositionsProperty);
        AffectsMeasure<FretboardView>(StringCountProperty);
    }

    public FretboardView()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        _ringTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            if (RingLevel <= 0) _ringTimer!.Stop();
            InvalidateVisual();
        });
    }

    public int StringCount { get => GetValue(StringCountProperty); set => SetValue(StringCountProperty, value); }
    public int FretCount { get => GetValue(FretCountProperty); set => SetValue(FretCountProperty, value); }
    public IReadOnlyList<FretDot>? Dots { get => GetValue(DotsProperty); set => SetValue(DotsProperty, value); }
    public ICommand? FretClickedCommand { get => GetValue(FretClickedCommandProperty); set => SetValue(FretClickedCommandProperty, value); }
    public IImage? NeckImage { get => GetValue(NeckImageProperty); set => SetValue(NeckImageProperty, value); }
    public IReadOnlyList<double>? FretPositions { get => GetValue(FretPositionsProperty); set => SetValue(FretPositionsProperty, value); }
    public SoundingString? Sounding { get => GetValue(SoundingProperty); set => SetValue(SoundingProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SoundingProperty && Sounding is not null)
        {
            _ringStart = DateTime.UtcNow;
            _ringTimer.Start();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        var wanted = PadTop + PadBottom + StringCount * Math.Clamp(width / 18, 36, 58);
        return new Size(width, double.IsInfinity(availableSize.Height) ? wanted : Math.Min(wanted, availableSize.Height));
    }

    // ---- Geometry (shared by drawing and hit-testing) ----

    private double Left => NutZone;
    private double Right => Bounds.Width - PadRight;
    private double Top => PadTop + StringGap / 2;
    private double Bottom => Bounds.Height - PadBottom - StringGap / 2;
    private double StringGap => (Bounds.Height - PadTop - PadBottom) / Math.Max(1, StringCount);

    private Rect NeckRect => new(Left, PadTop, Right - Left, Bounds.Height - PadTop - PadBottom);

    /// <summary>X of fret wire n (0 = nut).</summary>
    private double FretX(int n)
    {
        if (n <= 0) return Left;
        double fraction;
        if (FretPositions is { } custom && custom.Count >= FretCount)
        {
            fraction = custom[Math.Min(n, FretCount) - 1];
        }
        else
        {
            var total = 1 - Math.Pow(2, -(FretCount + 0.5) / 12.0); // a little room after the last fret
            fraction = (1 - Math.Pow(2, -n / 12.0)) / total;
        }
        return Left + (Right - Left) * fraction;
    }

    /// <summary>Where a finger goes: just behind the fret wire (fret 0 = left of the nut).</summary>
    private double CellX(int fret) => fret == 0 ? Left / 2 : FretX(fret) - (FretX(fret) - FretX(fret - 1)) * 0.42;

    private double StringY(int stringIndex) => Bottom - stringIndex * StringGap;

    /// <summary>1 right after a pluck, fading to 0.</summary>
    private double RingLevel
    {
        get
        {
            if (Sounding is null) return 0;
            var t = (DateTime.UtcNow - _ringStart).TotalSeconds;
            return t >= RingSeconds ? 0 : Math.Exp(-t * 2.2) * (1 - t / RingSeconds);
        }
    }

    // ---- Rendering ----

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width < 100 || StringCount < 1) return;
        DrawNeck(ctx);
        DrawStrings(ctx);
        DrawDots(ctx);
    }

    private void DrawNeck(DrawingContext ctx)
    {
        var neck = NeckRect;
        if (NeckImage is { } image)
        {
            ctx.DrawImage(image, new Rect(image.Size), neck);
        }
        else
        {
            ctx.DrawRectangle(NeckBrush, NeckEdgePen, neck, 6, 6);

            var midY = (Top + Bottom) / 2;
            for (var f = 1; f <= FretCount; f++)
            {
                var x = (FretX(f - 1) + FretX(f)) / 2;
                if (f % 12 == 0)
                {
                    ctx.DrawEllipse(InlayBrush, null, new Point(x, midY - StringGap), 5, 5);
                    ctx.DrawEllipse(InlayBrush, null, new Point(x, midY + StringGap), 5, 5);
                }
                else if (SingleInlays.Contains(f))
                {
                    ctx.DrawEllipse(InlayBrush, null, new Point(x, midY), 5, 5);
                }
                ctx.DrawLine(FretPen, new Point(FretX(f), neck.Top + 1), new Point(FretX(f), neck.Bottom - 1));
            }
            ctx.DrawLine(NutPen, new Point(Left, neck.Top), new Point(Left, neck.Bottom));
        }

        for (var f = 1; f <= FretCount; f++)
            DrawText(ctx, f.ToString(CultureInfo.InvariantCulture),
                new Point((FretX(f - 1) + FretX(f)) / 2, neck.Bottom + 15), 11, NumberBrush, FontWeight.Normal);
    }

    private void DrawStrings(DrawingContext ctx)
    {
        var ring = RingLevel;
        for (var s = 0; s < StringCount; s++)
        {
            var y = StringY(s);
            var gauge = 0.9 + (StringCount - 1 - s) * 0.38;    // low strings are thicker
            var wound = s < StringCount / 2;
            var color = wound ? Color.Parse("#B5A99A") : Color.Parse("#C9CDD4");
            ctx.DrawLine(new Pen(new SolidColorBrush(color, 0.55), gauge), new Point(Left / 2 + 6, y), new Point(Right, y));

            if (ring > 0 && Sounding is { } snd && snd.StringIndex == s)
                DrawSoundingLength(ctx, s, snd.Fret, gauge, ring);
        }
    }

    /// <summary>Lights up the part of the string that vibrates: from the pressed fret to the bridge.</summary>
    private void DrawSoundingLength(DrawingContext ctx, int stringIndex, int fret, double gauge, double level)
    {
        var x0 = fret == 0 ? Left : FretX(fret);
        var x1 = Right;
        var y = StringY(stringIndex);
        var t = (DateTime.UtcNow - _ringStart).TotalSeconds;
        var amplitude = Math.Min(StringGap * 0.12, 5) * level;

        // Standing wave: sin(πu) envelope, oscillating over time.
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            const int segments = 60;
            var phase = Math.Sin(t * 55);
            g.BeginFigure(new Point(x0, y), false);
            for (var i = 1; i <= segments; i++)
            {
                var u = i / (double)segments;
                g.LineTo(new Point(x0 + (x1 - x0) * u, y + Math.Sin(Math.PI * u) * amplitude * phase));
            }
            g.EndFigure(false);
        }

        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(GlowColor, 0.18 * level), gauge + 10, lineCap: PenLineCap.Round), geometry);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(GlowColor, 0.35 * level), gauge + 4, lineCap: PenLineCap.Round), geometry);
        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Colors.White, 0.85 * level), gauge + 0.6, lineCap: PenLineCap.Round), geometry);
    }

    private void DrawDots(DrawingContext ctx)
    {
        if (Dots is null) return;
        var radius = Math.Min(15, StringGap * 0.38);
        foreach (var dot in Dots)
        {
            if (dot.StringIndex >= StringCount || dot.Fret > FretCount) continue;
            var c = new Point(CellX(dot.Fret), StringY(dot.StringIndex));
            var color = dot.IsRoot ? RootColor : NoteColor;

            // soft outer glow
            ctx.DrawEllipse(new RadialGradientBrush
            {
                GradientStops = { new GradientStop(Color.FromArgb(70, color.R, color.G, color.B), 0.45), new GradientStop(Colors.Transparent, 1) },
            }, null, c, radius * 2, radius * 2);

            // glass body: tinted, see-through, brighter rim
            ctx.DrawEllipse(new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(60, color.R, color.G, color.B), 0),
                    new GradientStop(Color.FromArgb(120, color.R, color.G, color.B), 0.85),
                    new GradientStop(Color.FromArgb(170, color.R, color.G, color.B), 1),
                },
            }, new Pen(new SolidColorBrush(color, 0.95), 1.3), c, radius, radius);

            // specular highlight
            ctx.DrawEllipse(new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(110, 255, 255, 255), 0), new GradientStop(Colors.Transparent, 1) },
            }, null, new Point(c.X, c.Y - radius * 0.45), radius * 0.62, radius * 0.38);

            DrawText(ctx, dot.Label, c, radius * 0.78, Brushes.White, FontWeight.SemiBold);
        }
    }

    private static void DrawText(DrawingContext ctx, string text, Point center, double size, IBrush brush, FontWeight weight)
    {
        var face = weight == FontWeight.SemiBold ? LabelFont : new Typeface(FontFamily.Default, FontStyle.Normal, weight);
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush);
        ctx.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }

    // ---- Input ----

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);

        var stringIndex = (int)Math.Round((Bottom - p.Y) / StringGap);
        if (stringIndex < 0 || stringIndex >= StringCount || p.X > Right) return;

        var fret = 0;
        if (p.X > Left)
        {
            fret = 1;
            while (fret < FretCount && p.X > FretX(fret)) fret++;
        }

        var arg = (stringIndex, fret);
        if (FretClickedCommand?.CanExecute(arg) == true)
            FretClickedCommand.Execute(arg);
        e.Handled = true;
    }
}
