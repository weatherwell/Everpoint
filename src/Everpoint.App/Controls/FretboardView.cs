using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Everpoint.App.Controls;

/// <summary>
/// Draws a guitar neck with highlighted dots. Clicking a cell executes
/// <see cref="FretClickedCommand"/> with a (stringIndex, fret) tuple.
/// String index 0 is the lowest string and is drawn at the bottom, like in tabs.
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

    private const double NutZone = 46;   // space left of the nut for open strings
    private const double PadRight = 18;
    private const double PadTop = 22;
    private const double PadBottom = 34; // room for fret numbers
    private static readonly int[] SingleInlays = [3, 5, 7, 9, 15, 17, 19, 21];

    private static readonly IBrush NeckBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#2A1E1A"), 0), new GradientStop(Color.Parse("#1B1412"), 1) },
    };
    private static readonly IPen FretPen = new Pen(new SolidColorBrush(Color.Parse("#B8BEC6")), 2);
    private static readonly IPen NutPen = new Pen(new SolidColorBrush(Color.Parse("#E8E1D3")), 6);
    private static readonly IBrush InlayBrush = new SolidColorBrush(Color.Parse("#40FFFFFF"));
    private static readonly IBrush NumberBrush = new SolidColorBrush(Color.Parse("#80FFFFFF"));
    private static readonly IBrush StringBrush = new SolidColorBrush(Color.Parse("#D9D4CB"));
    private static readonly Color RootColor = Color.Parse("#FF8A3D");
    private static readonly Color NoteColor = Color.Parse("#2EC4B6");
    private static readonly Typeface LabelFont = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    static FretboardView()
    {
        AffectsRender<FretboardView>(StringCountProperty, FretCountProperty, DotsProperty);
        AffectsMeasure<FretboardView>(StringCountProperty);
    }

    public FretboardView() => Cursor = new Cursor(StandardCursorType.Hand);

    public int StringCount { get => GetValue(StringCountProperty); set => SetValue(StringCountProperty, value); }
    public int FretCount { get => GetValue(FretCountProperty); set => SetValue(FretCountProperty, value); }
    public IReadOnlyList<FretDot>? Dots { get => GetValue(DotsProperty); set => SetValue(DotsProperty, value); }
    public ICommand? FretClickedCommand { get => GetValue(FretClickedCommandProperty); set => SetValue(FretClickedCommandProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 900 : availableSize.Width;
        // Grow with the window, but keep strings at a comfortable 36–60 px apart.
        var wanted = PadTop + PadBottom + StringCount * Math.Clamp(width / 18, 36, 60);
        return new Size(width, double.IsInfinity(availableSize.Height) ? wanted : Math.Min(wanted, availableSize.Height));
    }

    // ---- Geometry ----

    private double Left => NutZone;
    private double Right => Bounds.Width - PadRight;
    private double Top => PadTop;
    private double Bottom => Bounds.Height - PadBottom;
    private double StringGap => (Bottom - Top) / Math.Max(1, StringCount - 1);

    /// <summary>X of the fret wire n (0 = nut). Real guitars: spacing shrinks by 2^(1/12) per fret.</summary>
    private double FretX(int n)
    {
        var total = 1 - Math.Pow(2, -FretCount / 12.0);
        return Left + (Right - Left) * (1 - Math.Pow(2, -n / 12.0)) / total;
    }

    /// <summary>Center of the cell where a finger goes (fret 0 = left of the nut).</summary>
    private double CellX(int fret) => fret == 0 ? Left / 2 : (FretX(fret - 1) + FretX(fret)) / 2;

    private double StringY(int stringIndex) => Bottom - stringIndex * StringGap;

    // ---- Rendering ----

    public override void Render(DrawingContext ctx)
    {
        if (Bounds.Width < 100 || StringCount < 1) return;

        var neck = new Rect(Left, Top - StringGap / 2, Right - Left, Bottom - Top + StringGap);
        ctx.DrawRectangle(NeckBrush, null, neck, 10, 10);

        // Inlays
        var midY = (Top + Bottom) / 2;
        for (var f = 1; f <= FretCount; f++)
        {
            var x = CellX(f);
            if (f % 12 == 0)
            {
                ctx.DrawEllipse(InlayBrush, null, new Point(x, midY - StringGap), 6, 6);
                ctx.DrawEllipse(InlayBrush, null, new Point(x, midY + StringGap), 6, 6);
            }
            else if (SingleInlays.Contains(f))
            {
                ctx.DrawEllipse(InlayBrush, null, new Point(x, midY), 6, 6);
            }
            DrawText(ctx, f.ToString(CultureInfo.InvariantCulture), new Point(x, Bottom + StringGap / 2 + 14), 12, NumberBrush);
        }

        // Frets and nut
        for (var f = 1; f <= FretCount; f++)
            ctx.DrawLine(FretPen, new Point(FretX(f), neck.Top), new Point(FretX(f), neck.Bottom));
        ctx.DrawLine(NutPen, new Point(Left, neck.Top), new Point(Left, neck.Bottom));

        // Strings: thicker for lower strings
        for (var s = 0; s < StringCount; s++)
        {
            var thickness = 1 + (StringCount - 1 - s) * 0.45;
            var y = StringY(s);
            ctx.DrawLine(new Pen(StringBrush, thickness), new Point(Left / 2, y), new Point(Right, y));
        }

        // Dots
        if (Dots is null) return;
        var radius = Math.Min(15, StringGap * 0.42);
        foreach (var dot in Dots)
        {
            if (dot.StringIndex >= StringCount || dot.Fret > FretCount) continue;
            var center = new Point(CellX(dot.Fret), StringY(dot.StringIndex));
            var color = dot.IsRoot ? RootColor : NoteColor;

            // soft glow
            var glow = new RadialGradientBrush
            {
                GradientStops = { new GradientStop(Color.FromArgb(110, color.R, color.G, color.B), 0), new GradientStop(Colors.Transparent, 1) },
            };
            ctx.DrawEllipse(glow, null, center, radius * 1.9, radius * 1.9);
            ctx.DrawEllipse(new SolidColorBrush(color), new Pen(new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)), 1.2), center, radius, radius);
            DrawText(ctx, dot.Label, center, radius * 0.8, new SolidColorBrush(Color.Parse("#14161C")));
        }
    }

    private static void DrawText(DrawingContext ctx, string text, Point center, double size, IBrush brush)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFont, size, brush);
        ctx.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }

    // ---- Input ----

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var p = e.GetPosition(this);

        var stringIndex = (int)Math.Round((Bottom - p.Y) / StringGap);
        if (stringIndex < 0 || stringIndex >= StringCount) return;

        var fret = 0;
        if (p.X > Left)
        {
            fret = 1;
            while (fret < FretCount && p.X > FretX(fret)) fret++;
            if (p.X > Right) return;
        }

        var arg = (stringIndex, fret);
        if (FretClickedCommand?.CanExecute(arg) == true)
            FretClickedCommand.Execute(arg);
        e.Handled = true;
    }
}
