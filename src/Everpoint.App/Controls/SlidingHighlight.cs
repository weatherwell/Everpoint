using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Everpoint.App.Controls;

/// <summary>
/// Wraps a row of choices (a ListBox, or buttons marked "selected") and draws the light pill behind the chosen one,
/// gliding to the next choice instead of jumping. The choices themselves draw no background when selected.
/// </summary>
public sealed class SlidingHighlight : Decorator
{
    public static readonly StyledProperty<IBrush?> HighlightProperty =
        AvaloniaProperty.Register<SlidingHighlight, IBrush?>(nameof(Highlight), new SolidColorBrush(Color.Parse("#E8ECF5")));

    public IBrush? Highlight { get => GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    private Rect? _shown;
    private Rect? _target;
    private TimeSpan? _lastFrame;
    private bool _animating;
    private Control? _chosen;

    public SlidingHighlight()
    {
        LayoutUpdated += (_, _) => Retarget();
        // moved elsewhere (a phone puts the sections at the bottom): start afresh there
        DetachedFromVisualTree += (_, _) => { _animating = false; _target = null; _shown = null; _chosen = null; };
    }

    /// <summary>Where the chosen item is now, relative to this control.</summary>
    private Rect? FindTarget(out Control? chosenItem)
    {
        chosenItem = null;
        if (Child is null) return null;
        foreach (var v in Child.GetVisualDescendants())
        {
            Control? chosen = v switch
            {
                ListBoxItem { IsSelected: true } item => item,
                Button b when b.Classes.Contains("selected") => b,
                _ => null,
            };
            if (chosen is null || !chosen.IsEffectivelyVisible) continue;
            var topLeft = chosen.TranslatePoint(new Point(0, 0), this);
            if (topLeft is null) return null;
            chosenItem = chosen;
            return new Rect(topLeft.Value.X, topLeft.Value.Y, chosen.Bounds.Width, chosen.Bounds.Height);
        }
        return null;
    }

    private void Retarget()
    {
        var target = FindTarget(out var chosen);
        if (target == _target) return;
        // the same choice, only moved by the layout (a resize, rows rewrapped): jump there, no glide
        var first = _target is null || _shown is null || chosen == _chosen;
        _chosen = chosen;
        _target = target;
        if (target is null) { _shown = null; InvalidateVisual(); return; }
        var topLevel = TopLevel.GetTopLevel(this);
        if (first || topLevel is null)
        {
            _animating = false;
            _shown = target; // appears where it is, no slide from nowhere
            InvalidateVisual();
            return;
        }
        if (!_animating)
        {
            _animating = true;
            _lastFrame = null;
            topLevel.RequestAnimationFrame(Step);
        }
    }

    private void Step(TimeSpan now)
    {
        if (_target is not { } target || _shown is not { } shown) { _animating = false; return; }
        var dt = _lastFrame is { } last ? (now - last).TotalSeconds : 1 / 60.0;
        _lastFrame = now;
        var k = 1 - Math.Exp(-dt * 16); // eases out: quick at first, settling gently
        Rect next = new(shown.X + (target.X - shown.X) * k, shown.Y + (target.Y - shown.Y) * k,
            shown.Width + (target.Width - shown.Width) * k, shown.Height + (target.Height - shown.Height) * k);
        var done = Math.Abs(next.X - target.X) < 0.3 && Math.Abs(next.Width - target.Width) < 0.3 && Math.Abs(next.Y - target.Y) < 0.3;
        _shown = done ? target : next;
        InvalidateVisual();
        if (done) _animating = false;
        else if (TopLevel.GetTopLevel(this) is { } topLevel) topLevel.RequestAnimationFrame(Step);
        else { _shown = target; _animating = false; }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_shown is { } r && Highlight is { } brush)
            context.DrawRectangle(brush, null, r, r.Height / 2, r.Height / 2);
    }
}
