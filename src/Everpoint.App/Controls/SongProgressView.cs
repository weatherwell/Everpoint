using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Everpoint.App.Controls;

/// <summary>
/// The whole song as one line in the playback bar: how far in it you are, where its parts start (ticks, their names in
/// the tooltip), and a click or a drag anywhere to go there.
/// </summary>
public sealed class SongProgressView : Control
{
    public static readonly StyledProperty<double> PositionProperty =
        AvaloniaProperty.Register<SongProgressView, double>(nameof(Position));

    /// <summary>How far in the song, 0 to 1.</summary>
    public double Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    public static readonly StyledProperty<IReadOnlyList<double>?> MarksProperty =
        AvaloniaProperty.Register<SongProgressView, IReadOnlyList<double>?>(nameof(Marks));

    /// <summary>Where the parts start, 0 to 1.</summary>
    public IReadOnlyList<double>? Marks { get => GetValue(MarksProperty); set => SetValue(MarksProperty, value); }

    public static readonly StyledProperty<ICommand?> SeekCommandProperty =
        AvaloniaProperty.Register<SongProgressView, ICommand?>(nameof(SeekCommand));

    /// <summary>Called with the place clicked, 0 to 1.</summary>
    public ICommand? SeekCommand { get => GetValue(SeekCommandProperty); set => SetValue(SeekCommandProperty, value); }

    private static readonly IBrush TrackBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
    private static readonly IBrush MarkBrush = new SolidColorBrush(Color.Parse("#66FFFFFF"));
    private static readonly IBrush FillBrush = ColorTheme.Track(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#FFB37A"), 0), new GradientStop(Color.Parse("#FF8FB8"), 0.55), new GradientStop(Color.Parse("#BE9BFF"), 1) },
    });
    private static readonly IBrush KnobBrush = Brushes.White;

    private const double Pad = 7;
    private bool _dragging;

    static SongProgressView()
    {
        AffectsRender<SongProgressView>(PositionProperty, MarksProperty);
        FocusableProperty.OverrideDefaultValue<SongProgressView>(false);
    }

    public SongProgressView()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        Height = 24;
        MinWidth = 80;
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width - 2 * Pad;
        if (w <= 0) return;
        var y = Bounds.Height / 2;
        ctx.DrawRectangle(TrackBrush, null, new Rect(Pad, y - 2, w, 4), 2, 2);
        var p = Math.Clamp(Position, 0, 1);
        if (p > 0) ctx.DrawRectangle(FillBrush, null, new Rect(Pad, y - 2, w * p, 4), 2, 2);
        foreach (var m in Marks ?? [])
            if (m > 0.001) ctx.DrawRectangle(MarkBrush, null, new Rect(Pad + w * Math.Clamp(m, 0, 1) - 0.75, y - 6, 1.5, 12));
        ctx.DrawEllipse(KnobBrush, null, new Point(Pad + w * p, y), 5.5, 5.5);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        Seek(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) Seek(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    private double _lastSeek = -1;

    private void Seek(double x)
    {
        var w = Bounds.Width - 2 * Pad;
        if (w <= 0) return;
        var f = Math.Clamp((x - Pad) / w, 0, 1);
        if (Math.Abs(f - _lastSeek) < 0.002) return;
        _lastSeek = f;
        if (SeekCommand?.CanExecute(f) == true) SeekCommand.Execute(f);
    }
}
