using System.Globalization;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Everpoint.Core.Model;

namespace Everpoint.App.Controls;

/// <summary>
/// The phrase as a tab strip, drawn the way printed tabs are: six string lines with the fret numbers on them, the rhythm
/// under them (stems, beams, flags, dots, triplets, rests as their signs) and the time signature where it changes.
/// A step's width grows only a little with its length, so long notes and rests don't leave holes; each bar gets a
/// little air after its line. Clicking a step executes <see cref="SelectStepCommand"/> with its index.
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

    /// <summary>The time signatures: where the song starts and wherever they change.</summary>
    public static readonly StyledProperty<IReadOnlyList<(double Start, int Numerator, int Denominator)>?> MetersProperty =
        AvaloniaProperty.Register<PhraseLaneView, IReadOnlyList<(double Start, int Numerator, int Denominator)>?>(nameof(Meters));

    public IReadOnlyList<(double Start, int Numerator, int Denominator)>? Meters { get => GetValue(MetersProperty); set => SetValue(MetersProperty, value); }

    /// <summary>The tempo where the song starts and wherever it changes, written over the bar as a printed score does.</summary>
    public static readonly StyledProperty<IReadOnlyList<(double Start, int Bpm)>?> TemposProperty =
        AvaloniaProperty.Register<PhraseLaneView, IReadOnlyList<(double Start, int Bpm)>?>(nameof(Tempos));

    public IReadOnlyList<(double Start, int Bpm)>? Tempos { get => GetValue(TemposProperty); set => SetValue(TemposProperty, value); }

    /// <summary>The open strings' names, low string first: written at the start of every row.</summary>
    public static readonly StyledProperty<IReadOnlyList<string>?> StringNamesProperty =
        AvaloniaProperty.Register<PhraseLaneView, IReadOnlyList<string>?>(nameof(StringNames));

    public IReadOnlyList<string>? StringNames { get => GetValue(StringNamesProperty); set => SetValue(StringNamesProperty, value); }

    /// <summary>The sheet stops where the song does, with a closing double bar line (Play); the editor keeps empty bars to write in.</summary>
    public static readonly StyledProperty<bool> EndsAtSongProperty =
        AvaloniaProperty.Register<PhraseLaneView, bool>(nameof(EndsAtSong));

    public bool EndsAtSong { get => GetValue(EndsAtSongProperty); set => SetValue(EndsAtSongProperty, value); }

    /// <summary>x of the song's end, where the closing bar line stands.</summary>
    private double SongEndX => BarX(TotalWhole);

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

    private const double PxPerWhole = 220;  // only past the song's end, for the empty bars
    private const double MinStepWidth = 24; // a 32nd: still room for its fret numbers
    private const double SixteenthWidth = 26;
    private const double PerDoubling = 15;  // each doubling of the length adds this much: ♬ 26, ♪ 41, ♩ 56, ½ 71, 1 86
    private const double BarAir = 10;       // after a bar line, before its first note
    private const double MeterWidth = 30;   // a time signature after the bar line
    private const double PadX = 20;
    private const double SymbolRow = 20;    // bar numbers, part names and marks (h, p, sl, bends) above the strings
    private const double RhythmRow = 30;    // stems, beams and flags under the strings
    private const double SpanRow = 13;      // each "P.M. ----|" / "let ring ----|" line above them

    /// <summary>Marks that last over several notes: drawn once with a line to where they end, as in printed tabs.</summary>
    private static readonly (string Mark, string Label)[] SpanMarks = [("PM", "P.M."), ("LR", "let ring")];
    private const double PadBottom = RhythmRow + 6; // the rhythm and its triplet marks
    private const double StringGap = 16;

    private static readonly IBrush LineBrush = new SolidColorBrush(Color.Parse("#30FFFFFF"));
    private static readonly IPen BarPen = new Pen(new SolidColorBrush(Color.Parse("#55FFFFFF")), 1.2);
    private static readonly IBrush BlockBrush = new SolidColorBrush(Color.Parse("#14FFFFFF"));
    private static readonly IBrush SelectedBrush = ColorTheme.Track(new SolidColorBrush(Color.Parse("#405B7CFF")));
    private static readonly IPen SelectedPen = new Pen(ColorTheme.Track(new SolidColorBrush(Color.Parse("#AA5B7CFF"))), 1.2);
    private static readonly IBrush RangeBrush = ColorTheme.Track(new SolidColorBrush(Color.Parse("#268B6BFF")));
    private static readonly IPen RangePen = new Pen(ColorTheme.Track(new SolidColorBrush(Color.Parse("#B08B6BFF"))), 1.2);
    private static readonly IBrush RangeTextBrush = ColorTheme.Track(new SolidColorBrush(Color.Parse("#B6A8FF")));
    private static readonly IBrush PlayingBrush = ColorTheme.Track(new SolidColorBrush(Color.Parse("#14FFB37A")));
    private static readonly IPen PlayingPen = new Pen(ColorTheme.Track(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FFB37A"), 0),
            new GradientStop(Color.Parse("#FF8FB8"), 0.5),
            new GradientStop(Color.Parse("#BE9BFF"), 1),
        },
    }), 1.8);
    private static readonly IBrush FretBg = new SolidColorBrush(Color.Parse("#E6101116"));
    private static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#ECEEF3"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#8C919D"));

    static PhraseLaneView()
    {
        AffectsRender<PhraseLaneView>(StepsProperty, SelectedIndexProperty, PlayingIndexProperty, StringCountProperty, BarStartsProperty, SectionsProperty, FlippedProperty,
            RangeStartProperty, RangeEndProperty, SelectedStringProperty, SelectionEndProperty, MetersProperty, TemposProperty, StringNamesProperty);
        AffectsMeasure<PhraseLaneView>(StepsProperty, StringCountProperty, BarStartsProperty, MetersProperty, MaxSheetHeightProperty, VisibleRowsProperty,
            EndsAtSongProperty, SectionsProperty, TemposProperty);
    }

    public PhraseLaneView()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        _cursor = new CursorLayer(this) { IsHitTestVisible = false };
        VisualChildren.Add(_cursor);
    }

    public IReadOnlyList<PhraseStep>? Steps { get => GetValue(StepsProperty); set => SetValue(StepsProperty, value); }
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public int PlayingIndex { get => GetValue(PlayingIndexProperty); set => SetValue(PlayingIndexProperty, value); }

    /// <summary>Where the sound is, in steps (12.5: halfway through step 12); the cursor glides along by it. −1: not playing.</summary>
    public static readonly StyledProperty<double> PlayingProgressProperty =
        AvaloniaProperty.Register<PhraseLaneView, double>(nameof(PlayingProgress), -1);

    public double PlayingProgress { get => GetValue(PlayingProgressProperty); set => SetValue(PlayingProgressProperty, value); }

    /// <summary>
    /// The cursor on a layer of its own over the sheet: it moves many times a second, and only it is drawn again then,
    /// not the whole sheet.
    /// </summary>
    private sealed class CursorLayer(PhraseLaneView sheet) : Control
    {
        public override void Render(DrawingContext ctx) => sheet.DrawCursor(ctx);
    }

    private readonly CursorLayer _cursor;

    protected override Size ArrangeOverride(Size finalSize)
    {
        _cursor.Arrange(new Rect(finalSize));
        return finalSize;
    }

    /// <summary>The cursor: a lit outline in the logo's colours with a soft glow, the notes clear under it, gliding from one step to the next.</summary>
    private void DrawCursor(DrawingContext ctx)
    {
        var steps = Steps;
        var at = PlayingProgress >= 0 ? PlayingProgress : PlayingIndex;
        if (steps is not { Count: > 0 } || at < 0 || PlayingIndex < 0) return;
        Layout();
        LayOutRows(Bounds.Width);
        var i = Math.Clamp((int)Math.Floor(at), 0, steps.Count - 1);
        if (Math.Abs(i - PlayingIndex) > 1) i = PlayingIndex; // the step changed before the glide caught up
        var frac = i == (int)Math.Floor(at) ? at - i : 0;
        var r = RowOf(_startX[i]);
        // towards the next step on the same row; at a row's end only to the end of its own block
        var next = i + 1 < _startX.Length && RowOf(_startX[i + 1]) == r && i + 1 < steps.Count ? _startX[i + 1] : EndX(i) - 2;
        var x = _startX[i] + (next - _startX[i]) * frac;
        var top = Math.Min(Y(0), Y(StringCount - 1));
        var bottom = Math.Max(Y(0), Y(StringCount - 1));
        var rect = new Rect(x + 2 - _rows[r], r * RowHeight + top - 8, Math.Min(EndX(i) - _startX[i] - 4, 26), bottom - top + 16);
        ctx.DrawRectangle(PlayingBrush, PlayingPen, new RoundedRect(rect, 6),
            new BoxShadows(new BoxShadow { Blur = 10, Spread = 0, Color = ColorTheme.Map(Color.Parse("#90FF8FB8")) }));
    }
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
        ScrollTo(scroll, RowOf(_startX[index]) * RowHeight);
    }

    // ---- The strip follows the playing cursor, but not while the user looks around in it ----

    /// <summary>How long after the user last scrolled or clicked the strip it goes back to following the cursor.</summary>
    private static readonly TimeSpan FollowAgainAfter = TimeSpan.FromSeconds(5);

    private System.Diagnostics.Stopwatch? _touched; // since the user last scrolled or clicked here
    private double _ownOffset = -1;                 // where the strip itself scrolled last
    private bool _clicking;
    private ScrollViewer? _scroll;

    private bool UserIsLooking => _touched is { } t && t.Elapsed < FollowAgainAfter;

    private void ScrollTo(ScrollViewer scroll, double y)
    {
        scroll.Offset = new Vector(scroll.Offset.X, Math.Max(0, y));
        _ownOffset = scroll.Offset.Y; // after it was kept within the limits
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
        if (_scroll is null || e.OffsetDelta.Y == 0 || e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0) return; // resized, not scrolled
        if (Math.Abs(_scroll.Offset.Y - _ownOffset) > 1) _touched = System.Diagnostics.Stopwatch.StartNew();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        _cursor?.InvalidateVisual(); // (null while the base constructor sets its defaults)
        if (change.Property == PlayingProgressProperty) return;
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

    /// <summary>The row of a step comes into view: as the first row shown, so the rows after it can be read ahead.</summary>
    private void ScrollToStep(int index)
    {
        if (Steps is not { } steps || index >= steps.Count) return;
        Layout();
        if (Avalonia.VisualTree.VisualExtensions.FindAncestorOfType<ScrollViewer>(this) is not { } scroll) return;
        var top = RowOf(_startX[Math.Min(index, _startX.Length - 1)]) * RowHeight;
        if (top < scroll.Offset.Y - 1 || top + RowHeight > scroll.Offset.Y + scroll.Viewport.Height + 1)
            ScrollTo(scroll, top);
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

    private double[] _air = [0];                     // room before a step: a bar line's air and a time signature
    private (IReadOnlyList<PhraseStep>?, IReadOnlyList<double>?, object?) _layoutKey;

    /// <summary>A step's own width: grows by the same amount each time its length doubles.</summary>
    private static double StepWidth(NoteDuration duration) =>
        Math.Max(MinStepWidth, SixteenthWidth + PerDoubling * Math.Log2(duration.Value * 16));

    private void Layout()
    {
        var steps = Steps ?? [];
        var key = (steps, BarStarts, (object?)Meters);
        if (ReferenceEquals(steps, _laidOut) && ReferenceEquals(key.Item2, _layoutKey.Item2) && ReferenceEquals(key.Item3, _layoutKey.Item3)) return;
        _laidOut = steps;
        _layoutKey = key;
        _startWhole = new double[steps.Count + 1];
        _startX = new double[steps.Count + 1];
        _air = new double[steps.Count + 1];
        var bars = BarStarts ?? [];
        var meters = Meters ?? [];
        var bar = 0;
        var x = PadX;
        for (var i = 0; i <= steps.Count; i++)
        {
            if (i > 0) _startWhole[i] = _startWhole[i - 1] + steps[i - 1].Duration.Value;
            // a bar begins here: air after its line, and its time signature when that changes
            while (bar < bars.Count && bars[bar] < _startWhole[i] - 1e-9) bar++;
            var air = 0.0;
            if (bar < bars.Count && Math.Abs(bars[bar] - _startWhole[i]) < 1e-9 && i < steps.Count)
                air = BarAir + (meters.Any(m => Math.Abs(m.Start - _startWhole[i]) < 1e-9) ? MeterWidth : 0);
            _air[i] = air;
            x += air;
            _startX[i] = x;
            if (i < steps.Count) x += StepWidth(steps[i].Duration);
        }
        (_lineX, _lineAir) = ((double[])_startX.Clone(), (double[])_air.Clone());
        _rowsWidth = -1; // rows again, from these
        LayOutMarks(steps);
        LayOutRhythm(steps);
    }

    private double[] _lineX = [PadX], _lineAir = [0]; // the line before its rows were stretched to the strip's width

    /// <summary>x of a bar line at a position: before the air of the step that starts there.</summary>
    private double BarX(double whole)
    {
        Layout();
        var i = Array.BinarySearch(_startWhole, whole);
        if (i < 0) for (var k = 0; k < _startWhole.Length; k++) if (Math.Abs(_startWhole[k] - whole) < 1e-9) { i = k; break; }
        return i >= 0 && i < _startX.Length ? _startX[i] - _air[i] + 2 : X(whole);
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
            double left = _startX[i] + 2, right = _startX[i + 1] - _air[i + 1] - 2;
            // one-note marks (x, h/p, sl, >, bends); P.M. and let ring are drawn as lines above
            // (a muted "x" stands in place of the fret number, and h or p depends on the note before)
            // slides are their slanted lines, hammer-ons and pull-offs their arcs, bends their arrows: no letters for them
            var own = step.Marks?.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(m => m is not ("x" or "h/p") && !m.StartsWith("sl", StringComparison.Ordinal) && SpanMarks.All(sm => sm.Mark != m)) ?? [];
            var marks = step.Tied ? "" : string.Join(" ", step.Notes.Select(n => n.Technique is { Vibrato: true } ? "~" : null)
                .OfType<string>().Distinct().Concat(own));
            if (marks.Length == 0) continue;
            var markLeft = Math.Max(left + (_air[i] > 0 ? 16 : 2), labelsEnd + 4); // clear of the bar's number
            var markWidth = Label(marks, 10, AccentBrush).Width;
            if (markLeft + markWidth > right + 2) continue; // only inside its own block
            _marks[i] = (marks, markLeft - _startX[i]); // from the step's start: the rows may stretch the line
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

    private double EndX(int i) => _startX[i + 1] - _air[i + 1];

    // ---- Rows: the line of bars is cut into rows the width of the strip, at bar lines, as on a printed page ----

    private const double RowGap = 10;

    /// <summary>How many rows the sheet shows at once (the scroll viewer around it is kept that high).</summary>
    public static readonly StyledProperty<int> VisibleRowsProperty =
        AvaloniaProperty.Register<PhraseLaneView, int>(nameof(VisibleRows), 3);

    public int VisibleRows { get => GetValue(VisibleRowsProperty); set => SetValue(VisibleRowsProperty, value); }

    /// <summary>The most the sheet may take in height (a low window): fewer rows then, but always whole ones and at least one.</summary>
    public static readonly StyledProperty<double> MaxSheetHeightProperty =
        AvaloniaProperty.Register<PhraseLaneView, double>(nameof(MaxSheetHeight), double.PositiveInfinity);

    public double MaxSheetHeight { get => GetValue(MaxSheetHeightProperty); set => SetValue(MaxSheetHeightProperty, value); }

    /// <summary>How high the sheet's window is: as many whole rows as are wanted and fit.</summary>
    public double SheetHeight(int rows) => rows * RowHeight - RowGap + 8;

    public int RowsThatFit => double.IsFinite(MaxSheetHeight)
        ? Math.Max(1, (int)Math.Floor((MaxSheetHeight - 8 + RowGap) / RowHeight))
        : Math.Max(1, VisibleRows);
    private double[] _rows = [0, double.MaxValue]; // where each row starts on the line (and the last one ends)
    private double _rowsWidth = -1;
    private object? _rowsFor;

    private double RowHeight => PadTop + (StringCount - 1) * StringGap + PadBottom + RowGap;

    /// <summary>The whole line as long as it is drawn: the song and a few empty bars after it.</summary>
    private double LineLength => EndsAtSong && Steps is { Count: > 0 } ? SongEndX + 2
        : Math.Max(_startX[^1] + 0.25 * PxPerWhole + PadX, BarStarts is { Count: > 0 } b ? BarX(b[^1]) + PadX : 0);

    private void LayOutRows(double width)
    {
        Layout();
        if (width == _rowsWidth && ReferenceEquals(_rowsFor, _layoutKey.Item1) && _rowsFor is not null) return;
        (_rowsWidth, _rowsFor) = (width, _layoutKey.Item1);
        (_startX, _air) = ((double[])_lineX.Clone(), (double[])_lineAir.Clone());
        var rows = new List<double> { 0 };
        var room = Math.Max(200, width - PadX);
        var length = LineLength;
        var cuts = (BarStarts ?? []).Where(b => b > 1e-9).Select(b => BarX(b) - 2 - PadX).ToList(); // a row starts with its bar line
        while (length - rows[^1] > room)
        {
            var start = rows[^1];
            var cut = cuts.LastOrDefault(c => c > start + 1 && c - start <= room);
            if (cut <= start + 1) // one bar wider than a row: cut it between two notes
                cut = _startX.LastOrDefault(x => x - 4 - PadX > start + 1 && x - 4 - start <= room, start + room + 4) - 4 - PadX; // the note before it still clear of the edge
            rows.Add(cut);
        }
        rows.Add(length);
        // every full row is stretched to the strip's width, as a printed page lines its bars up on both sides
        var line = rows.ToArray();
        var justified = new double[line.Length];
        for (var r = 0; r + 1 < line.Length; r++)
        {
            var last = r + 2 == line.Length;
            // the margin before the first bar line stays as it is; the bars themselves get wider
            var scale = last || line[r + 1] - line[r] <= PadX ? 1 : (room - PadX) / (line[r + 1] - line[r] - PadX);
            justified[r + 1] = justified[r] + (last ? line[r + 1] - line[r] : room);
            for (var i = 0; i < _startX.Length; i++)
                if (_lineX[i] >= line[r] - 1e-6 && (_lineX[i] < line[r + 1] - 1e-6 || last))
                {
                    _startX[i] = justified[r] + PadX + (_lineX[i] - line[r] - PadX) * scale;
                    _air[i] = _lineAir[i] * scale;
                }
        }
        _rows = justified;
    }

    private int RowCount => _rows.Length - 1;

    /// <summary>The first step that starts in a row (not the last one of the row before, which ends there).</summary>
    private int FirstFrom(double from)
    {
        var i = LastAt(_startX, from);
        return i < _startX.Length - 1 && _startX[i] < from - 1e-6 ? i + 1 : i;
    }

    /// <summary>The row a place on the line is in.</summary>
    private int RowOf(double x)
    {
        for (var r = 1; r < _rows.Length - 1; r++) if (x < _rows[r]) return r - 1;
        return Math.Max(0, _rows.Length - 2);
    }

    /// <summary>A point on the screen as a place on the line (the row it is in, and where in that row).</summary>
    private Point ToLine(Point p)
    {
        var r = Math.Clamp((int)Math.Floor(p.Y / RowHeight), 0, Math.Max(0, RowCount - 1));
        return new Point(p.X + _rows[r], p.Y - r * RowHeight);
    }

    // ---- Rhythm under the strings ----

    private IReadOnlyList<(int First, int Last)> _beamGroups = []; // notes of one beat joined by beams
    private IReadOnlyList<(int First, int Last)> _triplets = [];   // "3" under each three of a triplet run

    /// <summary>How many beams (or flags) a length has: ♪ 1, ♬ 2, 32nd 3.</summary>
    private static int Beams(NoteDuration d) => d.Base.Denominator switch { >= 32 => 3, 16 => 2, 8 => 1, _ => 0 };

    /// <summary>Notes of the same beat are beamed together, as printed music does; a rest or a longer note breaks the group.</summary>
    private void LayOutRhythm(IReadOnlyList<PhraseStep> steps)
    {
        var bars = BarStarts ?? [];
        var meters = Meters ?? [];
        var groups = new List<(int, int)>();
        int? open = null;
        (int Bar, int Beat) openBeat = (-1, -1);
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var at = _startWhole[i];
            var barStart = bars.LastOrDefault(b => b <= at + 1e-9);
            var bar = bars.Count(b => b <= at + 1e-9);
            var (num, den) = meters.LastOrDefault(m => m.Start <= at + 1e-9) is { Numerator: > 0 } m ? (m.Numerator, m.Denominator) : (4, 4);
            var beat = den == 8 && num % 3 == 0 ? 3 / 8.0 : den >= 8 ? 1 / 4.0 : 1.0 / den;
            var beatIndex = (int)Math.Floor((at - barStart) / beat + 1e-6);
            var beamable = !step.IsRest && Beams(step.Duration) > 0;
            if (open is { } first && (!beamable || openBeat != (bar, beatIndex)))
            {
                groups.Add((first, i - 1));
                open = null;
            }
            if (beamable && open is null) { open = i; openBeat = (bar, beatIndex); }
        }
        if (open is { } last) groups.Add((last, steps.Count - 1));
        _beamGroups = groups;

        var triplets = new List<(int, int)>();
        for (var i = 0; i < steps.Count; i++)
        {
            if (!steps[i].Duration.IsTriplet) continue;
            var run = i;
            while (run + 1 < steps.Count && steps[run + 1].Duration.IsTriplet) run++;
            for (var k = i; k <= run; k += 3) triplets.Add((k, Math.Min(k + 2, run)));
            i = run;
        }
        _triplets = triplets;
    }

    private static readonly IPen StemPen = new Pen(new SolidColorBrush(Color.Parse("#9AA0AD")), 1.2);
    private static readonly IBrush StemBrush = new SolidColorBrush(Color.Parse("#9AA0AD"));

    /// <summary>The note's x: where its fret number stands.</summary>
    private double NoteX(int i) => _startX[i] + 13;

    /// <summary>Stems, beams, flags, dots and triplet marks under the strings; rests as their own signs on the strings.</summary>
    private void DrawRhythm(DrawingContext ctx, IReadOnlyList<PhraseStep> steps, double from, double to, double top, double bottom)
    {
        var stemTop = bottom + 9;
        var stemEnd = bottom + RhythmRow - 4;
        var first = FirstFrom(from);
        for (var i = first; i < steps.Count && _startX[i] <= to; i++)
        {
            var step = steps[i];
            var d = step.Duration;
            var x = NoteX(i);
            if (step.IsRest)
            {
                DrawRest(ctx, d, x, top, bottom);
                continue;
            }
            if (d.Base.Denominator <= 1) continue;                      // a whole note: no stem
            var start = d.Base.Denominator == 2 ? stemTop + 9 : stemTop; // a half: a short stem
            ctx.DrawLine(StemPen, new Point(x, start), new Point(x, stemEnd));
            if (d.IsDotted) ctx.DrawEllipse(StemBrush, null, new Point(x + 5, stemEnd - 3), 1.6, 1.6);
        }
        foreach (var (a, b) in _beamGroups)
        {
            if (_startX[a] > to || _startX[a] < from - 1e-6) continue; // (one of the row before ends here)
            if (a == b) // alone in its beat: flags
            {
                var x = NoteX(a);
                for (var k = 0; k < Beams(steps[a].Duration); k++)
                {
                    var y = stemEnd - k * 4;
                    ctx.DrawLine(StemPen, new Point(x, y), new Point(x + 6, y - 5));
                }
                continue;
            }
            for (var i = a; i < b; i++)
            {
                double x0 = NoteX(i), x1 = NoteX(i + 1);
                int here = Beams(steps[i].Duration), next = Beams(steps[i + 1].Duration);
                for (var k = 0; k < Math.Max(here, next); k++)
                {
                    var y = stemEnd - 1.25 - k * 4;
                    if (k < Math.Min(here, next)) ctx.DrawRectangle(StemBrush, null, new Rect(x0, y, x1 - x0, 2.5));
                    else if (k < here && (i == a || Beams(steps[i - 1].Duration) <= k)) ctx.DrawRectangle(StemBrush, null, new Rect(x0, y, 7, 2.5)); // a stub toward the next
                    else if (k < next && (i + 1 == b || Beams(steps[i + 2].Duration) <= k)) ctx.DrawRectangle(StemBrush, null, new Rect(x1 - 7, y, 7, 2.5));
                }
            }
        }
        foreach (var (a, b) in _triplets)
        {
            if (_startX[a] > to || _startX[a] < from - 1e-6) continue;
            Text(ctx, "3", new Point((NoteX(a) + NoteX(b)) / 2, stemEnd + 8), 9, MutedBrush);
        }
    }

    /// <summary>Rests as printed music draws them, in the middle of the strings.</summary>
    private static void DrawRest(DrawingContext ctx, NoteDuration d, double x, double top, double bottom)
    {
        var mid = (top + bottom) / 2;
        var line = top + (bottom - top) * 0.4;
        switch (d.Base.Denominator)
        {
            case 1: ctx.DrawRectangle(StemBrush, null, new Rect(x - 6, line, 12, 5)); break;      // hangs from a line
            case 2: ctx.DrawRectangle(StemBrush, null, new Rect(x - 6, line + (bottom - top) * 0.2 - 5, 12, 5)); break; // sits on one
            case 4:
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(x - 3, mid - 12), false);
                    c.LineTo(new Point(x + 3, mid - 5));
                    c.LineTo(new Point(x - 2, mid + 1));
                    c.LineTo(new Point(x + 3, mid + 7));
                    c.QuadraticBezierTo(new Point(x - 4, mid + 5), new Point(x, mid + 12));
                    c.EndFigure(false);
                }
                ctx.DrawGeometry(null, RestPen, g);
                break;
            }
            default:
            {
                var flags = Beams(d);
                for (var k = 0; k < flags; k++)
                {
                    var y = mid - 7 + k * 6;
                    ctx.DrawEllipse(StemBrush, null, new Point(x - 3 - k * 1.2, y), 2.2, 2.2);
                    ctx.DrawLine(RestPen, new Point(x - 3 - k * 1.2, y + 1), new Point(x + 4 - k * 1.2, y - 1));
                }
                ctx.DrawLine(RestPen, new Point(x + 4, mid - 8), new Point(x - 1 - flags * 1.2, mid + 9));
                break;
            }
        }
        if (d.IsDotted) ctx.DrawEllipse(StemBrush, null, new Point(x + 8, mid - 3), 1.6, 1.6);
    }

    private static readonly IPen RestPen = new Pen(new SolidColorBrush(Color.Parse("#9AA0AD")), 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    /// <summary>A time signature: two numbers over each other across the strings.</summary>
    private static void DrawMeter(DrawingContext ctx, int numerator, int denominator, double x, double top, double bottom)
    {
        var h = bottom - top;
        Text(ctx, numerator.ToString(CultureInfo.InvariantCulture), new Point(x, top + h * 0.25), 26, MeterBrush);
        Text(ctx, denominator.ToString(CultureInfo.InvariantCulture), new Point(x, top + h * 0.75), 26, MeterBrush);
    }

    private static readonly IBrush MeterBrush = new SolidColorBrush(Color.Parse("#D6D9E0"));

    private double PadTop
    {
        get
        {
            Layout();
            return SymbolRow + _spanRows * SpanRow + (HasHead ? HeadRow : 0);
        }
    }

    private const double HeadRow = 16; // the parts' names and tempo marks: the top line, over P.M. and let ring

    private bool HasHead => Sections is { Count: > 0 } || Tempos is { Count: > 0 };

    /// <summary>y of the top line: the parts' names and tempo marks.</summary>
    private double HeadY => PadTop - SymbolRow - _spanRows * SpanRow - HeadRow / 2 - 2;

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
        if (_scroll is null || _scroll.Viewport.Height <= 0) return (0, double.MaxValue);
        return (_scroll.Offset.Y, _scroll.Offset.Y + _scroll.Viewport.Height);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Layout();
        var width = double.IsInfinity(availableSize.Width) ? LineLength : availableSize.Width;
        LayOutRows(width);
        if (_scroll is not null)
        {
            // fitted to the page: exactly the height left, the rows scroll inside it (a part of the next one may show)
            var fitted = double.IsFinite(MaxSheetHeight);
            _scroll.MaxHeight = fitted ? MaxSheetHeight : SheetHeight(RowsThatFit);
            _scroll.MinHeight = fitted ? MaxSheetHeight : 0;
        }
        return new Size(width, RowCount * RowHeight - RowGap + 8);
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
        LayOutRows(Bounds.Width);
        var (shownFrom, shownTo) = Shown();
        var around = shownTo - shownFrom < double.MaxValue ? (shownTo - shownFrom) / 2 : 0; // a scroll this far needs no new drawing
        _drawn = (shownFrom - around, shownTo + around);
        for (var r = 0; r < RowCount; r++)
        {
            var y = r * RowHeight;
            if (y + RowHeight < _drawn.From || y > _drawn.To) continue;
            var start = _rows[r];
            using (ctx.PushClip(new Rect(0, y - 2, Bounds.Width, RowHeight + 2)))
            using (ctx.PushTransform(Matrix.CreateTranslation(-start, y)))
                RenderRow(ctx, start, Math.Min(_rows[r + 1] + PadX, start + Bounds.Width),
                    r < RowCount - 1 ? _rows[r + 1] + PadX : EndsAtSong && Steps is { Count: > 0 } ? SongEndX : start + Bounds.Width - PadX);
        }
    }

    /// <summary>One row: the part of the line from <paramref name="from"/> to <paramref name="to"/>, its strings up to <paramref name="lineEnd"/>.</summary>
    private void RenderRow(DrawingContext ctx, double from, double to, double lineEnd)
    {

        var top = Math.Min(Y(0), Y(StringCount - 1));    // works the same when flipped
        var bottom = Math.Max(Y(0), Y(StringCount - 1));

        for (var s = 0; s < StringCount; s++)
            ctx.DrawRectangle(LineBrush, null, new Rect(from + PadX, Y(s), lineEnd - from - PadX, 1));
        // the strings' names in the margin of every row, so a row read on its own still says which string is which
        if (StringNames is { } names)
            for (var s = 0; s < StringCount && s < names.Count; s++)
                Text(ctx, names[s], new Point(from + PadX / 2 - 1, Y(s) + 0.5), 10.5, MutedBrush);

        // bar lines, each bar's number under its line, and the part's name after the number
        var sections = (Sections ?? []).GroupBy(x => Math.Round(x.Start, 6)).ToDictionary(g => g.Key, g => g.First().Name);
        var bar = 0;
        var songEnd = TotalWhole;
        const double labelRoom = 200; // a bar's number and the part's name stand to the right of its line
        foreach (var start in BarStarts ?? [])
        {
            var x = BarX(start);
            if (x > lineEnd + 0.5 || x > to) break;
            bar++;
            if (x < from - labelRoom) continue;
            if (EndsAtSong && start >= songEnd - 1e-9 && Steps is { Count: > 0 })
            {
                // the end: a thin line and a thick one, as a printed piece closes
                ctx.DrawLine(BarPen, new Point(x - 5, top), new Point(x - 5, bottom));
                ctx.DrawRectangle(MeterBrush, null, new Rect(x - 2, top, 3, bottom - top + 1));
                break;
            }
            if (start > 1e-9) ctx.DrawLine(BarPen, new Point(x, top), new Point(x, bottom)); // the first is the strings' own start
            if ((Meters ?? []).FirstOrDefault(m => Math.Abs(m.Start - start) < 1e-9) is { Numerator: > 0 } meter && start < songEnd - 1e-9)
                DrawMeter(ctx, meter.Numerator, meter.Denominator, x + BarAir / 2 + MeterWidth / 2, top, bottom);
            if (start >= songEnd - 1e-9) continue; // the empty bars after the end get no number
            // the bar's number over its line, as in printed tabs, and the part's name after it
            var number = Label(bar.ToString(CultureInfo.InvariantCulture), 9, MutedBrush);
            number.Draw(ctx, new Point(x - 1, top - 9 - number.Height / 2));
            // the part's name and the tempo on the top line, over P.M. and let ring, as a printed score heads a section
            var after = x - 1;
            if (sections.TryGetValue(Math.Round(start, 6), out var name))
            {
                var part = Label(name, 11.5, AccentBrush);
                part.Draw(ctx, new Point(after, HeadY - part.Height / 2));
                after += part.Width + 10;
            }
            if ((Tempos ?? []).FirstOrDefault(t => Math.Abs(t.Start - start) < 1e-9) is { Bpm: > 0 } tempo)
            {
                // a quarter note drawn by hand (the labels' font has no note sign), then "= 140"
                var y = HeadY;
                ctx.DrawEllipse(MutedBrush, null, new Point(after + 3, y + 3), 3, 2.2);
                ctx.DrawRectangle(MutedBrush, null, new Rect(after + 5.4, y - 6, 1, 9));
                LeftText(ctx, $"= {tempo.Bpm}", new Point(after + 10, y), 10, MutedBrush);
            }
        }
        foreach (var (start, name) in Sections ?? []) // a part that starts inside a bar
            if (!(BarStarts ?? []).Any(b => Math.Abs(b - start) < 1e-6))
                LeftText(ctx, name, new Point(X(start) + 4, HeadY), 11.5, AccentBrush);

        if (Steps is not { Count: > 0 } steps)
        {
            Text(ctx, Localization.Strings.Lane_Empty, new Point(X(0.5), (top + bottom) / 2), 12, MutedBrush);
            return;
        }

        // practice range (A–B): a band behind its steps
        if (ShownStart >= 0 && ShownEnd >= ShownStart && ShownEnd < steps.Count)
        {
            double a = _startX[ShownStart], b = EndX(ShownEnd);
            var band = new Rect(a - 1, top - 14, b - a + 2, bottom - top + 28);
            ctx.DrawRectangle(RangeBrush, RangePen, band, 8, 8);
            // grips on both edges: drag them to move the loop's start or end
            foreach (var gx in new[] { band.X, band.Right })
                ctx.DrawRectangle(RangeTextBrush, null, new Rect(gx - 2, band.Center.Y - 12, 4, 24), 2, 2);
        }

        DrawSpanMarks(ctx, from, to);
        DrawRhythm(ctx, steps, from, to, top, bottom);

        for (var i = FirstFrom(from); i < steps.Count && _startX[i] <= to; i++)
        {
            var step = steps[i];
            var rect = new Rect(_startX[i] + 2, top - 8, EndX(i) - _startX[i] - 4, bottom - top + 16);
            // no card around every step, as on paper: only the chosen one and the one sounding are lit
            if (IsSelected(i) && i != PlayingIndex) // the cursor is drawn on a layer of its own
                ctx.DrawRectangle(SelectedBrush, SelectedPen, rect.WithWidth(Math.Min(rect.Width, 26)), 6, 6);
            if (_marks[i] is var (marks, marksX))
            {
                var label = Label(marks, 10, AccentBrush);
                label.Draw(ctx, new Point(_startX[i] + marksX, PadTop - 12 - label.Height / 2));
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
            else if (step.IsRest) { } // its sign is drawn with the rhythm
            else
            {
                foreach (var note in step.Notes)
                {
                    var center = new Point(NoteX(i), Y(note.StringIndex));
                    var label = note.Style is { Dead: true } ? "x" : note.Fret.ToString(CultureInfo.InvariantCulture);
                    var chosen = i == SelectedIndex && note.StringIndex == SelectedString;
                    ctx.DrawRectangle(chosen ? ChosenBg : FretBg, null, new Rect(center.X - 9, center.Y - 8, 18, 16), 4, 4);
                    Text(ctx, label, center, 12, chosen ? ChosenText : note.Style is { IsHarmonic: true } ? AccentBrush : TextBrush);
                    if (note.Technique is { MaxBend: > 0 } bent) DrawBend(ctx, bent, center, top);
                    else if (step.Notes.Count > 1 && note.Technique is { Vibrato: true } shaken) DrawTechnique(ctx, shaken, center);
                    if (note.Style is { } style) DrawSlides(ctx, steps, i, note.StringIndex, style, center);
                    // hammer-on, pull-off, a slide played legato: one arc over the two notes, the same for all of them
                    if (note.Style is { Legato: true } && i > 0 && !steps[i - 1].IsRest
                        && steps[i - 1].Notes.Any(n => n.StringIndex == note.StringIndex))
                        DrawLegatoArc(ctx, NoteX(i - 1) + (steps[i - 1].Tied ? 3 : 0), center.X, center.Y);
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

    /// <summary>The arc of a hammer-on, pull-off or legato slide: over the fret numbers, from one to the next.</summary>
    private static void DrawLegatoArc(DrawingContext ctx, double x0, double x1, double y)
    {
        var top = y - 9;
        var arc = new StreamGeometry();
        using (var g = arc.Open())
        {
            g.BeginFigure(new Point(x0 + 2, top + 1), false);
            g.QuadraticBezierTo(new Point((x0 + x1) / 2, top - Math.Min(9, 4 + (x1 - x0) / 10)), new Point(x1 - 2, top + 1));
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, ArcPen, arc);
    }

    private static readonly IPen ArcPen = new Pen(new SolidColorBrush(Color.Parse("#C8D6D9E0")), 1.3, lineCap: PenLineCap.Round);

    /// <summary>
    /// A bend as printed: a curve from the fret number up to an arrow over the strings, how far it goes written above
    /// (¼, ½, full, 1½); a release comes back down beside it. A bend held from before the pick (pre-bend) goes straight up.
    /// </summary>
    private void DrawBend(DrawingContext ctx, Articulation bend, Point center, double stringsTop)
    {
        var top = Math.Max(4, stringsTop - 21); // the arrow ends over the strings, its amount above it
        var curve = bend.Curve is { Count: > 0 } c ? c : null;
        var pre = curve is not null && curve[0].Semitones > 0.25;
        var height = bend.MaxBend;
        var amount = height switch { <= 0.75 => "¼", <= 1.25 => "½", <= 2.5 => "full", _ => "1½" };
        var release = bend.Release || curve is not null && curve[^1].Semitones < height - 0.25;
        var tip = pre ? new Point(center.X, top + 9) : new Point(center.X + 14, top + 9);
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            if (pre)
            {
                s.BeginFigure(new Point(center.X, center.Y - 9), false);
                s.LineTo(tip);
            }
            else
            {
                s.BeginFigure(new Point(center.X + 9, center.Y), false);
                s.QuadraticBezierTo(new Point(tip.X, center.Y), tip);
            }
            s.EndFigure(false);
            // the arrowhead
            s.BeginFigure(new Point(tip.X - 3, tip.Y + 4), false);
            s.LineTo(tip);
            s.LineTo(new Point(tip.X + 3, tip.Y + 4));
            s.EndFigure(false);
            if (release)
            {
                var down = new Point(tip.X + 9, Math.Max(tip.Y + 8, Math.Min(center.Y - 9, tip.Y + 22)));
                s.BeginFigure(tip, false);
                s.QuadraticBezierTo(new Point(down.X, tip.Y), down);
                s.EndFigure(false);
                s.BeginFigure(new Point(down.X - 3, down.Y - 4), false);
                s.LineTo(down);
                s.LineTo(new Point(down.X + 3, down.Y - 4));
                s.EndFigure(false);
            }
        }
        ctx.DrawGeometry(null, BendPen, g);
        Text(ctx, amount, new Point(tip.X, top), 10, MutedBrush);
        if (bend.Vibrato) DrawTechnique(ctx, bend with { BendSemitones = 0, Curve = null }, center);
    }

    private static readonly IPen BendPen = new Pen(new SolidColorBrush(Color.Parse("#D6D9E0")), 1.3, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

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

    private static readonly IPen TechniquePen = new Pen(ColorTheme.Track(new SolidColorBrush(Color.Parse("#FFB37A"))), 1.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IBrush ChosenBg = new SolidColorBrush(Color.Parse("#ECEEF3"));
    private static readonly IBrush ChosenText = new SolidColorBrush(Color.Parse("#101116"));

    private static readonly IPen SlidePen = new Pen(ColorTheme.Track(new SolidColorBrush(Color.Parse("#FF8FB8"))), 1.8, lineCap: PenLineCap.Round);

    /// <summary>"P.M. -------|": the label on the first note of a run, a dashed line to its last note, a tick at the end.</summary>
    private void DrawSpanMarks(DrawingContext ctx, double from, double to)
    {
        foreach (var (wholeFirst, wholeLast, row, text) in _spans)
        {
            if (_startX[wholeLast + 1] < from || _startX[wholeFirst] > to) continue;
            // a run over a row's end is written on each row whole, "P.M. ---|" on both, as printed tabs do
            var first = wholeFirst;
            while (first < wholeLast && _startX[first] < from - 1e-6) first++;
            if (_startX[first] < from - 1e-6 || _startX[first] > to) continue;
            var last = wholeLast;
            var r = RowOf(_startX[first]);
            while (last > first && RowOf(_startX[last]) != r) last--;
            var x0 = _startX[first] + 3;
            var y = PadTop - SymbolRow - row * SpanRow - 4;
            var label = Label(text, 10, AccentBrush);
            label.Draw(ctx, new Point(x0, y - label.Height / 2));
            var lineFrom = x0 + label.Width + 3;
            var lineTo = EndX(last) - 4;
            if (lineTo <= lineFrom + 4) continue;
            ctx.DrawLine(SpanPen, new Point(lineFrom, y), new Point(lineTo, y));
            ctx.DrawLine(SpanEndPen, new Point(lineTo, y - 4), new Point(lineTo, y + 4));
        }
    }

    private static readonly IPen SpanPen = new Pen(ColorTheme.Track(new SolidColorBrush(Color.Parse("#B0FFB37A"))), 1, new DashStyle([3, 3], 0));
    private static readonly IPen SpanEndPen = new Pen(ColorTheme.Track(new SolidColorBrush(Color.Parse("#B0FFB37A"))), 1.2);
    /// <summary>Marks and part names: a soft blend of the logo's colours, orange → pink → violet across each label.</summary>
    private static readonly IBrush AccentBrush = ColorTheme.Track(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse("#FFB37A"), 0),
            new GradientStop(Color.Parse("#FF8FB8"), 0.55),
            new GradientStop(Color.Parse("#BE9BFF"), 1),
        },
    }, "#FFFFFF", "#D8F1FF", "#7FD4FF");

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
        double left = _startX[RangeStart], right = EndX(RangeEnd);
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
        var p = ToLine(e.GetPosition(this));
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
        step is { Tied: false, Notes.Count: > 1 } && Math.Abs(p.X - NoteX(index)) <= 13
            ? step.Notes.Where(n => Math.Abs(Y(n.StringIndex) - p.Y) <= StringGap / 2).Select(n => (int?)n.StringIndex).FirstOrDefault()
            : null;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Steps is not { Count: > 0 } steps) return;
        _touched = System.Diagnostics.Stopwatch.StartNew();
        Layout();
        if (EdgeAt(ToLine(e.GetPosition(this))) is var edge and not Edge.None)
        {
            _dragging = edge;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        var x = ToLine(e.GetPosition(this)).X;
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
                    if (NoteAt(steps[i], i, ToLine(e.GetPosition(this))) is { } note && SelectNoteCommand?.CanExecute((i, note)) == true) SelectNoteCommand.Execute((i, note));
                    else if (SelectStepCommand?.CanExecute(i) == true) SelectStepCommand.Execute(i);
                }
                finally { _clicking = false; }
                e.Handled = true;
                return;
            }
        }
    }
}
