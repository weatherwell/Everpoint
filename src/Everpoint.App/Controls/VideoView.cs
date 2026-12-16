using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Everpoint.App.Services;

namespace Everpoint.App.Controls;

/// <summary>
/// The place on the page for YouTube's player, which the browser draws over the app's picture. The player is kept
/// exactly here, scrolls with the page, and goes away (pausing) when it is out of sight or something opens over it:
/// nothing may cover it, and it may not play unseen.
/// </summary>
public sealed class VideoView : Control
{
    /// <summary>YouTube asks for at least 200 × 200.</summary>
    public const double Least = 202;

    private const double Wide = 16.0 / 9;

    /// <summary>A phone: the width is given. Otherwise the height is, by the tabs beside it.</summary>
    public bool FillsWidth
    {
        get => _fillsWidth;
        set { _fillsWidth = value; InvalidateMeasure(); }
    }

    private bool _fillsWidth;
    private double _height = 212;
    private TopLevel? _top;
    private (Rect, Rect, bool) _placed;

    /// <summary>The page's player; null where there is none.</summary>
    public IVideoPlayer? Player { get; set; }

    /// <summary>The part of the page it scrolls in.</summary>
    public Control? Window { get; set; }

    /// <summary>Dialogs over the page.</summary>
    public Control? Dialogs { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!FillsWidth) return new Size(Math.Round(_height * Wide), 0); // as high as the tabs, which it must not hold up
        var width = double.IsInfinity(availableSize.Width) ? 360 : availableSize.Width;
        return new Size(width, Math.Max(Least, Math.Round(width / Wide)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!FillsWidth && finalSize.Height >= Least && Math.Abs(finalSize.Height - _height) > 0.5)
        {
            _height = finalSize.Height;
            InvalidateMeasure();
        }
        return finalSize;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        if (_top is not null) _top.LayoutUpdated += OnLayout;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_top is not null) _top.LayoutUpdated -= OnLayout;
        _top = null;
    }

    private void OnLayout(object? sender, EventArgs e) => Place();

    private void Place()
    {
        if (Player is null || _top is null || Window is null) return;
        var here = RectOf(this);
        var window = RectOf(Window);
        var shown = IsEffectivelyVisible && here.Height > 1 && here.Intersect(window) is { Width: > 1, Height: > 1 }
                    && Dialogs is not { IsVisible: true } && !IsCovered(here);
        if (_placed == (here, window, shown)) return;
        _placed = (here, window, shown);
        Player.Place(here, window, shown);
    }

    private Rect RectOf(Control control) =>
        control.TransformToVisual(_top!) is { } to ? new Rect(control.Bounds.Size).TransformToAABB(to) : default;

    /// <summary>A menu or a list is open over it (a passing tooltip doesn't count).</summary>
    private bool IsCovered(Rect here) =>
        OverlayLayer.GetOverlayLayer(this) is { } layer && layer.Children.Any(c =>
            c.IsVisible && !c.GetVisualDescendants().Any(v => v is ToolTip) && RectOf(c).Intersects(here));
}
