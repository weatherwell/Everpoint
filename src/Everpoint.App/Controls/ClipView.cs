using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Everpoint.App.Services;

namespace Everpoint.App.Controls;

/// <summary>
/// A short video in the guide: its first frame, and in the browser the page's own player with its buttons laid exactly
/// over it. Like <see cref="VideoView"/> it scrolls with the text and goes away (pausing) out of sight or under a
/// dialog or a menu.
/// </summary>
public sealed class ClipView : Control
{
    /// <summary>The page's player; null where there is none (then only the first frame shows).</summary>
    public static IClipPlayer? Player { get; set; }

    /// <summary>Dialogs over the page.</summary>
    public static Control? Dialogs { get; set; }

    private static int _count;
    private readonly int _id = ++_count;
    private readonly string _source;
    private readonly Bitmap _poster;
    private TopLevel? _top;
    private (Rect, Rect, bool) _placed;
    private DispatcherTimer? _watch;

    /// <param name="source">The file next to the page, such as "clips/downstroke-1.mp4".</param>
    /// <param name="poster">Its first frame: its shape, and what shows until it plays.</param>
    public ClipView(string source, Bitmap poster) => (_source, _poster) = (source, poster);

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? 400 : available.Width;
        return new Size(width, Math.Round(width * _poster.Size.Height / _poster.Size.Width));
    }

    public override void Render(DrawingContext context) => context.DrawImage(_poster, new Rect(Bounds.Size));

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        if (_top is null || Player is null) return;
        _top.LayoutUpdated += OnLayout;
        // a menu opening over it lays out on its own, so it is looked for a few times a second as well
        _watch = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, OnLayout);
        _watch.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_top is not null) _top.LayoutUpdated -= OnLayout;
        _watch?.Stop();
        _watch = null;
        _top = null;
        _placed = default;
        Player?.Remove(_id);
    }

    private void OnLayout(object? sender, EventArgs e)
    {
        if (Player is null || _top is null) return;
        var here = RectOf(this);
        // the part of the page it can be seen in: every scrolling area around it cuts it (the text's own and the page's)
        var window = new Rect(_top.Bounds.Size);
        foreach (var scroller in this.GetVisualAncestors().OfType<ScrollViewer>()) window = window.Intersect(RectOf(scroller));
        var shown = IsEffectivelyVisible && here.Height > 1 && here.Intersect(window) is { Width: > 1, Height: > 1 }
                    && Dialogs is not { IsVisible: true } && !IsCovered(here);
        if (_placed == (here, window, shown)) return;
        _placed = (here, window, shown);
        Player.Place(_id, _source, here, window, shown);
    }

    private Rect RectOf(Visual control) =>
        control.TransformToVisual(_top!) is { } to ? new Rect(control.Bounds.Size).TransformToAABB(to) : default;

    /// <summary>A menu or a list is open over it (a passing tooltip doesn't count).</summary>
    private bool IsCovered(Rect here) => IsCoveredAt(this, here, RectOf);

    /// <summary>
    /// Something open over <paramref name="here"/>: a menu or a list, in the overlay layers over the page (the popups'
    /// own layer as well as the general one); a passing tooltip doesn't count.
    /// </summary>
    internal static bool IsCoveredAt(Visual self, Rect here, Func<Visual, Rect> rectOf) =>
        self.FindAncestorOfType<VisualLayerManager>() is { } layers && layers.GetVisualChildren().OfType<Panel>()
            .Where(l => l.GetType().Name.EndsWith("OverlayLayer") && !l.GetType().Name.StartsWith("LightDismiss"))
            .SelectMany(l => l.Children)
            .Any(c => c.IsVisible && !c.GetVisualDescendants().Any(v => v is ToolTip) && rectOf(c).Intersects(here));
}
