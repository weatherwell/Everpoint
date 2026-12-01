using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Everpoint.Core.Model;

namespace Everpoint.App.Controls;

/// <summary>
/// The phrase as a tab strip: six string lines, one block per step. A block's width is its duration,
/// so rhythm can be read at a glance; fret numbers sit on the strings like in a tab. Bar lines every 4/4.
/// Clicking a block executes <see cref="SelectStepCommand"/> with its index.
/// </summary>
public sealed class PhraseLaneView : Control
{
    public static readonly StyledProperty<IReadOnlyList<PhraseStep>?> StepsProperty =
        AvaloniaProperty.Register<PhraseLaneView, IReadOnlyList<PhraseStep>?>(nameof(Steps));

    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(SelectedIndex), -1);

    public static readonly StyledProperty<int> PlayingIndexProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(PlayingIndex), -1);

    public static readonly StyledProperty<int> StringCountProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(StringCount), 6);

    public static readonly StyledProperty<int> BeatsPerBarProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(BeatsPerBar), 4);

    public static readonly StyledProperty<ICommand?> SelectStepCommandProperty =
        AvaloniaProperty.Register<PhraseLaneView, ICommand?>(nameof(SelectStepCommand));

    private const double PxPerWhole = 360;  // a quarter = 90 px, a sixteenth = 22.5 px
    private const double PadX = 16;
    private const double PadTop = 22;       // room for duration symbols
    private const double PadBottom = 10;
    private const double StringGap = 15;

    private static readonly IBrush LineBrush = new SolidColorBrush(Color.Parse("#30FFFFFF"));
    private static readonly IPen BarPen = new Pen(new SolidColorBrush(Color.Parse("#55FFFFFF")), 1.2);
    private static readonly IBrush BlockBrush = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#405B7CFF"));
    private static readonly IPen SelectedPen = new Pen(new SolidColorBrush(Color.Parse("#AA5B7CFF")), 1.2);
    private static readonly IBrush PlayingBrush = new SolidColorBrush(Color.Parse("#70FFB37A"));
    private static readonly IBrush FretBg = new SolidColorBrush(Color.Parse("#E6101116"));
    private static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#ECEEF3"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#8C919D"));
    private static readonly Typeface Font = new(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);

    static PhraseLaneView()
    {
        AffectsRender<PhraseLaneView>(StepsProperty, SelectedIndexProperty, PlayingIndexProperty, StringCountProperty, BeatsPerBarProperty);
        AffectsMeasure<PhraseLaneView>(StepsProperty, StringCountProperty);
    }

    public PhraseLaneView() => Cursor = new Cursor(StandardCursorType.Hand);

    public IReadOnlyList<PhraseStep>? Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public int PlayingIndex { get => GetValue(PlayingIndexProperty); set => SetValue(PlayingIndexProperty, value); }
    public int StringCount { get => GetValue(StringCountProperty); set => SetValue(StringCountProperty, value); }
    public int BeatsPerBar { get => GetValue(BeatsPerBarProperty); set => SetValue(BeatsPerBarProperty, value); }
    private double BarLength => Math.Max(2, BeatsPerBar) / 4.0;
    public ICommand? SelectStepCommand { get => GetValue(SelectStepCommandProperty); set => SetValue(SelectStepCommandProperty, value); }

    private double TotalWhole => Steps?.Sum(s => s.Duration.Value) ?? 0;

    protected override Size MeasureOverride(Size availableSize)
    {
        var needed = PadX * 2 + Math.Max(1, Math.Ceiling(TotalWhole + 0.25)) * PxPerWhole;
        var width = double.IsInfinity(availableSize.Width) ? needed : Math.Max(availableSize.Width, needed);
        return new Size(width, PadTop + (StringCount - 1) * StringGap + PadBottom + 8);
    }

    private double X(double whole) => PadX + whole * PxPerWhole;
    private double Y(int stringIndex) => PadTop + 4 + (StringCount - 1 - stringIndex) * StringGap; // high e on top

    public override void Render(DrawingContext ctx)
    {
        var top = Y(StringCount - 1);
        var bottom = Y(0);

        for (var s = 0; s < StringCount; s++)
            ctx.DrawRectangle(LineBrush, null, new Rect(PadX, Y(s), Bounds.Width - PadX * 2, 1));

        // bar lines (4/4 or 3/4)
        for (var bar = 0; X(bar * BarLength) <= Bounds.Width - PadX + 0.5; bar++)
            ctx.DrawLine(BarPen, new Point(X(bar * BarLength), top - 4), new Point(X(bar * BarLength), bottom + 4));

        if (Steps is not { Count: > 0 } steps)
        {
            Text(ctx, "Pick a duration and click the neck", new Point(X(0.5), (top + bottom) / 2), 12, MutedBrush);
            return;
        }

        var t = 0.0;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var rect = new Rect(X(t) + 2, top - 8, Math.Max(6, step.Duration.Value * PxPerWhole - 4), bottom - top + 16);
            var fill = i == PlayingIndex ? PlayingBrush : i == SelectedIndex ? SelectedBrush : BlockBrush;
            ctx.DrawRectangle(fill, i == SelectedIndex ? SelectedPen : null, rect, 6, 6);

            Text(ctx, step.Duration.Symbol, new Point(rect.X + 10, PadTop - 12), 12, MutedBrush);
            if (step.Technique is { IsNone: false } technique)
                LeftText(ctx, technique.Mark, new Point(rect.X + 20, PadTop - 12), 11, AccentBrush);

            if (step.Tied && i > 0)
            {
                // a tie: a small arc over each held string from the previous step, frets faint in brackets
                foreach (var note in step.Notes)
                {
                    var y = Y(note.StringIndex) - 7;
                    var arc = new StreamGeometry();
                    using (var g = arc.Open())
                    {
                        g.BeginFigure(new Point(rect.X - 12, y), false);
                        g.QuadraticBezierTo(new Point(rect.X + 2, y - 9), new Point(rect.X + 16, y));
                        g.EndFigure(false);
                    }
                    ctx.DrawGeometry(null, new Pen(MutedBrush, 1.4), arc);
                    Text(ctx, $"({note.Fret})", new Point(rect.X + 16, Y(note.StringIndex)), 10, MutedBrush);
                }
            }
            else if (step.IsRest)
            {
                Text(ctx, "rest", new Point(rect.Center.X, rect.Center.Y), 11, MutedBrush);
            }
            else
            {
                foreach (var note in step.Notes)
                {
                    var center = new Point(rect.X + 11, Y(note.StringIndex));
                    var label = note.Fret.ToString(CultureInfo.InvariantCulture);
                    ctx.DrawRectangle(FretBg, null, new Rect(center.X - 8, center.Y - 7, 16, 14), 4, 4);
                    Text(ctx, label, center, 11, TextBrush);
                }
            }
            t += step.Duration.Value;
        }
    }

    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.Parse("#FFB37A"));

    private static void LeftText(DrawingContext ctx, string text, Point leftCenter, double size, IBrush brush)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush);
        ctx.DrawText(ft, new Point(leftCenter.X, leftCenter.Y - ft.Height / 2));
    }

    private static void Text(DrawingContext ctx, string text, Point center, double size, IBrush brush)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, size, brush);
        ctx.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Steps is not { Count: > 0 } steps) return;
        var whole = (e.GetPosition(this).X - PadX) / PxPerWhole;
        var t = 0.0;
        for (var i = 0; i < steps.Count; i++)
        {
            t += steps[i].Duration.Value;
            if (whole < t)
            {
                if (SelectStepCommand?.CanExecute(i) == true) SelectStepCommand.Execute(i);
                e.Handled = true;
                return;
            }
        }
    }
}
