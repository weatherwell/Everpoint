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

    /// <summary>Bar line positions in whole notes.</summary>
    public static readonly StyledProperty<IReadOnlyList<double>?> BarStartsProperty =
        AvaloniaProperty.Register<PhraseLaneView, IReadOnlyList<double>?>(nameof(BarStarts));

    /// <summary>Section names and where they start ("Intro", "Solo").</summary>
    public static readonly StyledProperty<IReadOnlyList<(double Start, string Name)>?> SectionsProperty =
        AvaloniaProperty.Register<PhraseLaneView, IReadOnlyList<(double Start, string Name)>?>(nameof(Sections));

    /// <summary>First and last step of the practice range (−1 = none), drawn as a band with A and B.</summary>
    /// <summary>The chosen note of the selected step, by its string; −1 = all of them.</summary>
    public static readonly StyledProperty<int> SelectedStringProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(SelectedString), -1);

    public int SelectedString { get => GetValue(SelectedStringProperty); set => SetValue(SelectedStringProperty, value); }

    /// <summary>A click on a fret number of a chord: (step, string).</summary>
    public static readonly StyledProperty<ICommand?> SelectNoteCommandProperty =
        AvaloniaProperty.Register<PhraseLaneView, ICommand?>(nameof(SelectNoteCommand));

    public ICommand? SelectNoteCommand { get => GetValue(SelectNoteCommandProperty); set => SetValue(SelectNoteCommandProperty, value); }

    /// <summary>The other end of a selection of several steps (dragged over); −1 = only the selected one.</summary>
    public static readonly StyledProperty<int> SelectionEndProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(SelectionEnd), -1);

    public static readonly StyledProperty<ICommand?> ExtendSelectionCommandProperty =
        AvaloniaProperty.Register<PhraseLaneView, ICommand?>(nameof(ExtendSelectionCommand));

    public static readonly StyledProperty<int> RangeStartProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(RangeStart), -1);

    public static readonly StyledProperty<int> RangeEndProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(RangeEnd), -1);

    /// <summary>Shift+click: executed with the step index to make a range from the selected step to it.</summary>
    public static readonly StyledProperty<ICommand?> SetLoopCommandProperty =
        AvaloniaProperty.Register<PhraseLaneView, ICommand?>(nameof(SetLoopCommand));

    public static readonly StyledProperty<ICommand?> SelectStepCommandProperty =
        AvaloniaProperty.Register<PhraseLaneView, ICommand?>(nameof(SelectStepCommand));

    private const double PxPerWhole = 400;  // a quarter = 100 px, a sixteenth = 25 px
    private const double MinStepWidth = 24; // a 32nd would be 12 px: too narrow for its fret numbers
    private const double PadX = 16;
    private const double SymbolRow = 22;    // room for duration symbols
    private const double SpanRow = 13;      // each "P.M. ----|" / "let ring ----|" line above them

    /// <summary>Marks that last over several notes: drawn once with a line to where they end, as in printed tabs.</summary>
    private static readonly (string Mark, string Label)[] SpanMarks = [("PM", "P.M."), ("LR", "let ring")];
    private const double PadBottom = 24; // room for bar numbers and section names
    private const double StringGap = 18;

    private static readonly IBrush LineBrush = new SolidColorBrush(Color.Parse("#30FFFFFF"));
    private static readonly IPen BarPen = new Pen(new SolidColorBrush(Color.Parse("#55FFFFFF")), 1.2);
    private static readonly IBrush BlockBrush = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#405B7CFF"));
    private static readonly IPen SelectedPen = new Pen(new SolidColorBrush(Color.Parse("#AA5B7CFF")), 1.2);
    private static readonly IBrush RangeBrush = new SolidColorBrush(Color.Parse("#268B6BFF"));
    private static readonly IPen RangePen = new Pen(new SolidColorBrush(Color.Parse("#B08B6BFF")), 1.2);
    private static readonly IBrush RangeTextBrush = new SolidColorBrush(Color.Parse("#B6A8FF"));
    private static readonly IBrush PlayingBrush = new SolidColorBrush(Color.Parse("#70FFB37A"));
    private static readonly IBrush FretBg = new SolidColorBrush(Color.Parse("#E6101116"));
    private static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#ECEEF3"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#8C919D"));

    static PhraseLaneView()
    {
        AffectsRender<PhraseLaneView>(StepsProperty, SelectedIndexProperty, PlayingIndexProperty, StringCountProperty, BarStartsProperty, SectionsProperty, FlippedProperty,
            RangeStartProperty, RangeEndProperty, SelectedStringProperty, SelectionEndProperty);
        AffectsMeasure<PhraseLaneView>(StepsProperty, StringCountProperty);
    }

    public PhraseLaneView() => Cursor = new Cursor(StandardCursorType.Hand);

    public IReadOnlyList<PhraseStep>? Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public int PlayingIndex { get => GetValue(PlayingIndexProperty); set => SetValue(PlayingIndexProperty, value); }
    public int StringCount { get => GetValue(StringCountProperty); set => SetValue(StringCountProperty, value); }
    public IReadOnlyList<double>? BarStarts { get => GetValue(BarStartsProperty); set => SetValue(BarStartsProperty, value); }
    public IReadOnlyList<(double Start, string Name)>? Sections { get => GetValue(SectionsProperty); set => SetValue(SectionsProperty, value); }

    /// <summary>Keeps the playing (or selected) step in view: the strip scrolls along with the song.</summary>
    /// <summary>Set to a step to show it at the left edge of the strip (a part picked, a track that starts later).</summary>
    public static readonly StyledProperty<int> AnchorProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(Anchor), -1);

    public int Anchor { get => GetValue(AnchorProperty); set => SetValue(AnchorProperty, value); }

    private void ScrollToLeft(int index)
    {
        if (Steps is not { } steps || index >= steps.Count) return;
        Layout();
        if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(this) is not { } scroll) return;
        _touched = null; // shown on purpose: follow the cursor again
        ScrollTo(scroll, _startX[index] - PadX);
    }

    // ---- The strip follows the playing cursor, but not while the user looks around in it ----

    /// <summary>How long after the user last scrolled or clicked the strip it goes back to following the cursor.</summary>
    private static readonly TimeSpan FollowAgainAfter = TimeSpan.FromSeconds(5);

    private System.Diagnostics.Stopwatch? _touched; // since the user last scrolled or clicked here
    private double _ownOffset = -1;                 // where the strip itself scrolled last
    private bool _clicking;
    private ScrollViewer? _scroll;

    private bool UserIsLooking => _touched is { } t && t.Elapsed < FollowAgainAfter;

    private void ScrollTo(ScrollViewer scroll, double x)
    {
        scroll.Offset = new Vector(Math.Max(0, x), scroll.Offset.Y);
        _ownOffset = scroll.Offset.X; // after it was kept within the limits
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroll = Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(this);
        if (_scroll is not null) _scroll.ScrollChanged += OnScrolled;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_scroll is not null) _scroll.ScrollChanged -= OnScrolled;
        _scroll = null;
    }

    /// <summary>Wheel, trackpad or scroll bar: any move that wasn't the strip's own.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (_scroll is not null && Shown() is var (from, to) && (from < _drawn.From || to > _drawn.To)) InvalidateVisual();
        if (_scroll is null || e.OffsetDelta.X == 0 || e.ExtentDelta.X != 0 || e.ViewportDelta.X != 0) return; // resized, not scrolled
        if (Math.Abs(_scroll.Offset.X - _ownOffset) > 1) _touched = System.Diagnostics.Stopwatch.StartNew();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AnchorProperty && change.NewValue is int anchor && anchor >= 0)
        {
            // after the new steps are laid out and measured
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ScrollToLeft(anchor), Avalonia.Threading.DispatcherPriority.Background);
            return;
        }
        var follows = change.Property == PlayingIndexProperty ? !UserIsLooking
            : change.Property == SelectedIndexProperty && !_clicking; // a clicked step is in view already
        if (follows && change.NewValue is int i && i >= 0)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => ScrollToStep(i), Avalonia.Threading.DispatcherPriority.Background);
    }

    private void ScrollToStep(int index)
    {
        if (Steps is not { } steps || index >= steps.Count) return;
        Layout();
        var x = _startX[Math.Min(index, _startX.Length - 1)];
        if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(this) is not { } scroll) return;
        var left = scroll.Offset.X;
        var right = left + scroll.Viewport.Width;
        if (x < left + 40 || x > right - 160)          // keep some context on both sides
            ScrollTo(scroll, x - 120);
    }
    public ICommand? SelectStepCommand { get => GetValue(SelectStepCommandProperty); set => SetValue(SelectStepCommandProperty, value); }
    public ICommand? SetLoopCommand { get => GetValue(SetLoopCommandProperty); set => SetValue(SetLoopCommandProperty, value); }
    public int RangeStart { get => GetValue(RangeStartProperty); set => SetValue(RangeStartProperty, value); }
    public int SelectionEnd { get => GetValue(SelectionEndProperty); set => SetValue(SelectionEndProperty, value); }
    public ICommand? ExtendSelectionCommand { get => GetValue(ExtendSelectionCommandProperty); set => SetValue(ExtendSelectionCommandProperty, value); }

    private bool IsSelected(int i) => i == SelectedIndex ||
        SelectedIndex >= 0 && SelectionEnd >= 0 && i >= Math.Min(SelectedIndex, SelectionEnd) && i <= Math.Max(SelectedIndex, SelectionEnd);
    public int RangeEnd { get => GetValue(RangeEndProperty); set => SetValue(RangeEndProperty, value); }

    // Layout: a block's width follows its duration, but never below MinStepWidth (fast runs get a little wider).
    // Worked out once per phrase: a song has thousands of steps, and the strip is drawn on every note.
    private IReadOnlyList<PhraseStep>? _laidOut;
    private double[] _startWhole = [0];
    private double[] _startX = [PadX];
    private double?[] _symbolX = [];                 // left edge of the duration sign above a block; null = no room for it
    private (string Text, double X)?[] _marks = [];  // a block's own marks (h/p, sl, x…), where they fit
    private IReadOnlyList<(int First, int Last, int Row, string Text)> _spans = []; // P.M. and let ring lines
    private int _spanRows;                           // how many lines they need above the blocks

    private double TotalWhole => _startWhole[^1];

    private void Layout()
    {
        var steps = Steps ?? [];
        if (ReferenceEquals(steps, _laidOut)) return;
        _laidOut = steps;
        _startWhole = new double[steps.Count + 1];
        _startX = new double[steps.Count + 1];
        _startX[0] = PadX;
        for (var i = 0; i < steps.Count; i++)
        {
            _startWhole[i + 1] = _startWhole[i] + steps[i].Duration.Value;
            _startX[i + 1] = _startX[i] + Math.Max(MinStepWidth, steps[i].Duration.Value * PxPerWhole);
        }
        LayOutMarks(steps);
    }

    /// <summary>The signs above the blocks: each only where it doesn't run into the one before.</summary>
    private void LayOutMarks(IReadOnlyList<PhraseStep> steps)
    {
        _symbolX = new double?[steps.Count];
        _marks = new (string, double)?[steps.Count];
        var labelsEnd = double.MinValue; // right edge of the last label: labels never overlap
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            double left = _startX[i] + 2, right = _startX[i + 1] - 2;
            // in a fast run of short notes the duration stands only where there is room (the first of a run)
            var width = Label(step.Duration.Symbol, 12, MutedBrush).Width;
            var symbolLeft = left + 10 - width / 2;
            if (symbolLeft > labelsEnd + 3)
            {
                _symbolX[i] = symbolLeft;
                labelsEnd = symbolLeft + width;
            }
            // one-note marks (x, h/p, sl, >, bends); P.M. and let ring are drawn as lines above
            // (a muted "x" stands in place of the fret number, and h or p depends on the note before)
            var own = step.Marks?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(m => m is not ("x" or "h/p") && SpanMarks.All(sm => sm.Mark != m)) ?? [];
            var before = i > 0 ? steps[i - 1] : null;
            var marks = step.Tied ? "" : string.Join(" ", step.Notes.Select(n => n.Technique?.Mark).Concat(step.Notes.Select(n => PhraseStep.LegatoMark(n, before)))
                .OfType<string>().Distinct().Concat(own));
            if (marks.Length == 0) continue;
            var markLeft = Math.Max(left + 20, labelsEnd + 4);
            var markWidth = Label(marks, 10, AccentBrush).Width;
            if (markLeft + markWidth > right + 2) continue; // only inside its own block
            _marks[i] = (marks, markLeft);
            labelsEnd = markLeft + markWidth;
        }

        var spans = new List<(int, int, int, string)>();
        _spanRows = 0;
        foreach (var (mark, text) in SpanMarks)
        {
            var has = steps.Select(s => HasMark(s, mark)).ToArray();
            if (!has.Contains(true)) continue;
            for (var i = 0; i < steps.Count; i++)
            {
                if (!has[i]) continue;
                var last = i;
                while (last + 1 < steps.Count && (has[last + 1] || steps[last + 1].Tied)) last++;
                spans.Add((i, last, _spanRows, text));
                i = last;
            }
            _spanRows++;
        }
        _spans = spans;
    }

    private double PadTop
    {
        get
        {
            Layout();
            return SymbolRow + _spanRows * SpanRow;
        }
    }

    private static bool HasMark(PhraseStep step, string mark) =>
        step.Marks is { } marks && marks.Split(' ').Contains(mark);

    /// <summary>The last of the ascending values that isn't after <paramref name="value"/> (the first one at least).</summary>
    private static int LastAt(double[] values, double value)
    {
        var i = Array.BinarySearch(values, value);
        return Math.Max(0, i >= 0 ? i : ~i - 1);
    }

    // ---- Only what is on screen (and a bit around it) is drawn ----

    private (double From, double To) _drawn = (0, -1); // what the last drawing covers

    private (double From, double To) Shown()
    {
        if (_scroll is null || _scroll.Viewport.Width <= 0) return (0, double.MaxValue);
        return (_scroll.Offset.X, _scroll.Offset.X + _scroll.Viewport.Width);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Layout();
        var needed = _startX[^1] + 0.25 * PxPerWhole + PadX;
        var width = double.IsInfinity(availableSize.Width) ? needed : Math.Max(availableSize.Width, needed);
        return new Size(width, PadTop + (StringCount - 1) * StringGap + PadBottom + 8);
    }

    /// <summary>x of a position in whole notes (inside a step: proportionally across its block).</summary>
    private double X(double whole)
    {
        Layout();
        var n = _startWhole.Length - 1;
        if (whole >= _startWhole[n]) return _startX[n] + (whole - _startWhole[n]) * PxPerWhole;
        var i = Math.Min(LastAt(_startWhole, whole + 1e-9), n - 1);
        var length = _startWhole[i + 1] - _startWhole[i];
        return _startX[i] + (length > 0 ? (whole - _startWhole[i]) / length : 0) * (_startX[i + 1] - _startX[i]);
    }
    /// <summary>High e on top as in tabs — or the low E on top when the neck is flipped, so both match.</summary>
    private double Y(int stringIndex) =>
        PadTop + 4 + (Flipped ? stringIndex : StringCount - 1 - stringIndex) * StringGap;

    public static readonly StyledProperty<bool> FlippedProperty =
        AvaloniaProperty.Register<PhraseLaneView, bool>(nameof(Flipped));

    public bool Flipped { get => GetValue(FlippedProperty); set => SetValue(FlippedProperty, value); }

    public override void Render(DrawingContext ctx)
    {
        Layout();
        var (from, to) = Shown();
        var around = to - from < double.MaxValue ? (to - from) / 2 : 0; // a scroll this far needs no new drawing
        _drawn = (from, to) = (from - around, to + around);

        var top = Math.Min(Y(0), Y(StringCount - 1));    // works the same when flipped
        var bottom = Math.Max(Y(0), Y(StringCount - 1));

        for (var s = 0; s < StringCount; s++)
            ctx.DrawRectangle(LineBrush, null, new Rect(PadX, Y(s), Bounds.Width - PadX * 2, 1));

        // bar lines, each bar's number under its line, and the part's name after the number
        var sections = (Sections ?? []).GroupBy(x => Math.Round(x.Start, 6)).ToDictionary(g => g.Key, g => g.First().Name);
        var bar = 0;
        var songEnd = TotalWhole;
        const double labelRoom = 200; // a bar's number and the part's name stand to the right of its line
        foreach (var start in BarStarts ?? [])
        {
            var x = X(start);
            if (x > Bounds.Width - PadX + 0.5 || x > to) break;
            bar++;
            if (x < from - labelRoom) continue;
            ctx.DrawLine(BarPen, new Point(x, top - 4), new Point(x, bottom + 4));
            if (start >= songEnd - 1e-9) continue; // the empty bars after the end get no number
            var number = Label(bar.ToString(CultureInfo.InvariantCulture), 9, MutedBrush);
            number.Draw(ctx, new Point(x + 3, bottom + 12 - number.Height / 2));
            if (sections.TryGetValue(Math.Round(start, 6), out var name))
                LeftText(ctx, name, new Point(x + 3 + number.Width + 5, bottom + 12), 10, AccentBrush);
        }
        foreach (var (start, name) in Sections ?? []) // a part that starts inside a bar
            if (!(BarStarts ?? []).Any(b => Math.Abs(b - start) < 1e-6))
                LeftText(ctx, name, new Point(X(start) + 4, bottom + 12), 10, AccentBrush);

        if (Steps is not { Count: > 0 } steps)
        {
            Text(ctx, Localization.Strings.Lane_Empty, new Point(X(0.5), (top + bottom) / 2), 12, MutedBrush);
            return;
        }

        // practice range (A–B): a band behind its steps
        if (ShownStart >= 0 && ShownEnd >= ShownStart && ShownEnd < steps.Count)
        {
            double a = _startX[ShownStart], b = _startX[ShownEnd + 1];
            var band = new Rect(a - 1, top - 14, b - a + 2, bottom - top + 28);
            ctx.DrawRectangle(RangeBrush, RangePen, band, 8, 8);
            // grips on both edges: drag them to move the loop's start or end
            foreach (var gx in new[] { band.X, band.Right })
                ctx.DrawRectangle(RangeTextBrush, null, new Rect(gx - 2, band.Center.Y - 12, 4, 24), 2, 2);
        }

        DrawSpanMarks(ctx, from, to);

        for (var i = LastAt(_startX, from); i < steps.Count && _startX[i] <= to; i++)
        {
            var step = steps[i];
            var rect = new Rect(_startX[i] + 2, top - 8, _startX[i + 1] - _startX[i] - 4, bottom - top + 16);
            var fill = i == PlayingIndex ? PlayingBrush : IsSelected(i) ? SelectedBrush : BlockBrush;
            ctx.DrawRectangle(fill, IsSelected(i) ? SelectedPen : null, rect, 6, 6);

            if (_symbolX[i] is { } symbolX)
            {
                var symbol = Label(step.Duration.Symbol, 12, MutedBrush);
                symbol.Draw(ctx, new Point(symbolX, PadTop - 12 - symbol.Height / 2));
            }
            if (_marks[i] is var (marks, marksX))
            {
                var label = Label(marks, 10, AccentBrush);
                label.Draw(ctx, new Point(marksX, PadTop - 12 - label.Height / 2));
            }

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
                    var held = new Point(rect.X + 16, Y(note.StringIndex));
                    Text(ctx, $"({note.Fret})", held, 10, MutedBrush);
                    if (note.Style is { SlideOut: not 0 } away) DrawSlides(ctx, steps, i, note.StringIndex, away with { SlideFrom = 0 }, held);
                }
            }
            else if (step.IsRest)
            {
                Text(ctx, Core.Localization.CoreText.Phrase_Rest, new Point(rect.Center.X, rect.Center.Y), 11, MutedBrush);
            }
            else
            {
                foreach (var note in step.Notes)
                {
                    var center = new Point(rect.X + 11, Y(note.StringIndex));
                    var label = note.Style is { Dead: true } ? "x" : note.Fret.ToString(CultureInfo.InvariantCulture);
                    var chosen = i == SelectedIndex && note.StringIndex == SelectedString;
                    ctx.DrawRectangle(chosen ? ChosenBg : FretBg, null, new Rect(center.X - 9, center.Y - 8, 18, 16), 4, 4);
                    Text(ctx, label, center, 12, chosen ? ChosenText : note.Style is { IsHarmonic: true } ? AccentBrush : TextBrush);
                    if (step.Notes.Count > 1 && note.Technique is { IsNone: false } technique) DrawTechnique(ctx, technique, center);
                    if (note.Style is { } style) DrawSlides(ctx, steps, i, note.StringIndex, style, center);
                }
            }
        }
    }

    /// <summary>
    /// Slides as printed tabs show them: a slanted line before the fret number (from the note before, or a short one out of
    /// nowhere) or after it. "/" goes up in pitch, "\\" down.
    /// </summary>
    private void DrawSlides(DrawingContext ctx, IReadOnlyList<PhraseStep> steps, int index, int stringIndex, NoteStyle style, Point center)
    {
        void Line(double x0, double x1, bool up) =>
            ctx.DrawLine(SlidePen, new Point(x0, center.Y + (up ? 5 : -5)), new Point(x1, center.Y + (up ? -5 : 5)));

        if (style.SlideFrom != 0)
        {
            var connected = index > 0 && steps[index - 1].Notes.Any(n => n.StringIndex == stringIndex) && (style.Legato || Math.Abs(style.SlideFrom) != 3);
            var from = connected ? _startX[index - 1] + (steps[index - 1].Tied ? 32 : 24) : center.X - 21;
            Line(Math.Min(from, center.X - 17), center.X - 10, style.SlideFrom < 0);
        }
        var goesOn = index + 1 < steps.Count && steps[index + 1].Tied; // then it is drawn where the tie ends
        if (style.SlideOut != 0 && !goesOn) Line(center.X + 11, center.X + 22, style.SlideOut > 0);
    }

    /// <summary>In a chord: which of its notes is bent (an arrow curving up beside the number) or shaken (a small wave).</summary>
    private static void DrawTechnique(DrawingContext ctx, Articulation technique, Point center)
    {
        double x = center.X + 10, y = center.Y;
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            if (technique.MaxBend > 0)
            {
                g.BeginFigure(new Point(x, y + 3), false);
                g.QuadraticBezierTo(new Point(x + 6, y + 3), new Point(x + 6, y - 6));
                g.EndFigure(false);
                g.BeginFigure(new Point(x + 3.5, y - 3), false);
                g.LineTo(new Point(x + 6, y - 6.5));
                g.LineTo(new Point(x + 8.5, y - 3));
                g.EndFigure(false);
            }
            else
            {
                g.BeginFigure(new Point(x, y), false);
                g.QuadraticBezierTo(new Point(x + 1.75, y - 5), new Point(x + 3.5, y));
                g.QuadraticBezierTo(new Point(x + 5.25, y + 5), new Point(x + 7, y));
                g.EndFigure(false);
            }
        }
        ctx.DrawGeometry(null, TechniquePen, line);
    }

    private static readonly IPen TechniquePen = new Pen(new SolidColorBrush(Color.Parse("#FFB37A")), 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IBrush ChosenBg = new SolidColorBrush(Color.Parse("#ECEEF3"));
    private static readonly IBrush ChosenText = new SolidColorBrush(Color.Parse("#101116"));

    private static readonly IPen SlidePen = new Pen(new SolidColorBrush(Color.Parse("#FF8FB8")), 1.8, lineCap: PenLineCap.Round);

    /// <summary>"P.M. -------|": the label on the first note of a run, a dashed line to its last note, a tick at the end.</summary>
    private void DrawSpanMarks(DrawingContext ctx, double from, double to)
    {
        foreach (var (first, last, row, text) in _spans)
        {
            var x0 = _startX[first] + 3;
            if (_startX[last + 1] < from || x0 > to) continue;
            var y = PadTop - SymbolRow - row * SpanRow - 4;
            var label = Label(text, 10, AccentBrush);
            label.Draw(ctx, new Point(x0, y - label.Height / 2));
            var lineFrom = x0 + label.Width + 3;
            var lineTo = _startX[last + 1] - 4;
            if (lineTo <= lineFrom + 4) continue;
            ctx.DrawLine(SpanPen, new Point(lineFrom, y), new Point(lineTo, y));
            ctx.DrawLine(SpanEndPen, new Point(lineTo, y - 4), new Point(lineTo, y + 4));
        }
    }

    private static readonly IPen SpanPen = new Pen(new SolidColorBrush(Color.Parse("#B0FFB37A")), 1, new DashStyle([3, 3], 0));
    private static readonly IPen SpanEndPen = new Pen(new SolidColorBrush(Color.Parse("#B0FFB37A")), 1.2);
    /// <summary>Marks and part names: a soft blend of the logo's colours, orange → pink → violet across each label.</summary>
    private static readonly IBrush AccentBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FFB37A"), 0),
            new GradientStop(Color.Parse("#FF8FB8"), 0.55),
            new GradientStop(Color.Parse("#BE9BFF"), 1),
        },
    };

    private static Avalonia.Media.TextFormatting.TextLayout Label(string text, double size, IBrush brush) =>
        Labels.Get(text, size, FontWeight.SemiBold, brush);

    private static void LeftText(DrawingContext ctx, string text, Point leftCenter, double size, IBrush brush)
    {
        var label = Label(text, size, brush);
        label.Draw(ctx, new Point(leftCenter.X, leftCenter.Y - label.Height / 2));
    }

    private static void Text(DrawingContext ctx, string text, Point center, double size, IBrush brush) =>
        Labels.DrawCentered(ctx, Label(text, size, brush), center);

    // ---- The loop's edges: drag them a step at a time (at least one step) ----

    private enum Edge { None, Start, End }
    private Edge _dragging;
    private (int First, int Last)? _preview; // while dragging: the loop as it will be

    private int ShownStart => _preview?.First ?? RangeStart;
    private int ShownEnd => _preview?.Last ?? RangeEnd;

    /// <summary>The loop's edge under the pointer, if any (a few pixels either side of the band).</summary>
    private Edge EdgeAt(Point p)
    {
        if (Steps is not { } steps || RangeStart < 0 || RangeEnd < RangeStart || RangeEnd >= steps.Count) return Edge.None;
        Layout();
        double left = _startX[RangeStart], right = _startX[RangeEnd + 1];
        // the middle of a short loop stays free for its step
        var inside = Math.Min(8, (right - left) / 4);
        if (p.X >= left - 8 && p.X <= left + inside) return Edge.Start;
        if (p.X <= right + 8 && p.X >= right - inside) return Edge.End;
        return Edge.None;
    }

    private void Drag(Point p)
    {
        if (Steps is not { Count: > 0 } steps) return;
        Layout();
        var edge = 0; // the nearest border between two steps
        for (var i = 1; i <= steps.Count; i++) if (Math.Abs(_startX[i] - p.X) < Math.Abs(_startX[edge] - p.X)) edge = i;
        var loop = _dragging == Edge.Start ? (Math.Min(edge, RangeEnd), RangeEnd) : (RangeStart, Math.Max(edge - 1, RangeStart)); // at least one step
        if (_preview != loop) { _preview = loop; InvalidateVisual(); }
    }

    /// <summary>The step under a point along the strip (the nearest one at either end).</summary>
    private int StepAt(double x)
    {
        if (Steps is not { Count: > 0 } steps) return -1;
        Layout();
        for (var i = 0; i < steps.Count; i++) if (x < _startX[i + 1]) return i;
        return steps.Count - 1;
    }

    private bool _selecting; // the mouse button held down on a step: dragging selects the steps it passes

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_dragging != Edge.None) { Drag(p); e.Handled = true; return; }
        if (_selecting && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            var i = StepAt(p.X);
            if (i >= 0 && ExtendSelectionCommand?.CanExecute(i) == true) ExtendSelectionCommand.Execute(i);
            e.Handled = true;
            return;
        }
        Cursor = EdgeAt(p) != Edge.None ? new Cursor(StandardCursorType.SizeWestEast) : Cursor.Default;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_selecting) { _selecting = false; e.Pointer.Capture(null); }
        if (_dragging == Edge.None) return;
        _dragging = Edge.None;
        if (_preview is { } loop && SetLoopCommand?.CanExecute(loop) == true) SetLoopCommand.Execute(loop);
        _preview = null;
        InvalidateVisual();
        e.Handled = true;
    }

    /// <summary>The string of the fret number under the pointer, in a step with several notes.</summary>
    private int? NoteAt(PhraseStep step, int index, Point p) =>
        step is { Tied: false, Notes.Count: > 1 } && Math.Abs(p.X - (_startX[index] + 13)) <= 13
            ? step.Notes.Where(n => Math.Abs(Y(n.StringIndex) - p.Y) <= StringGap / 2).Select(n => (int?)n.StringIndex).FirstOrDefault()
            : null;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Steps is not { Count: > 0 } steps) return;
        _touched = System.Diagnostics.Stopwatch.StartNew();
        Layout();
        if (EdgeAt(e.GetPosition(this)) is var edge and not Edge.None)
        {
            _dragging = edge;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        var x = e.GetPosition(this).X;
        // shift-click: the selection reaches to here
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && StepAt(x) is var to and >= 0 && ExtendSelectionCommand?.CanExecute(to) == true)
        {
            ExtendSelectionCommand.Execute(to);
            e.Handled = true;
            return;
        }
        // a mouse (not a finger: that scrolls the strip) held down and dragged selects several steps
        if (e.Pointer.Type == PointerType.Mouse && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _selecting = true;
            e.Pointer.Capture(this);
        }
        for (var i = 0; i < steps.Count; i++)
        {
            if (x < _startX[i + 1])
            {
                _clicking = true;
                try
                {
                    if (NoteAt(steps[i], i, e.GetPosition(this)) is { } note && SelectNoteCommand?.CanExecute((i, note)) == true) SelectNoteCommand.Execute((i, note));
                    else if (SelectStepCommand?.CanExecute(i) == true) SelectStepCommand.Execute(i);
                }
                finally { _clicking = false; }
                e.Handled = true;
                return;
            }
        }
    }
}
