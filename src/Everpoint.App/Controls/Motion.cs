using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Everpoint.App.Controls;

/// <summary>Short fades: what has just been shown appears softly instead of popping up.</summary>
public static class Motion
{
    private static readonly TimeSpan In = TimeSpan.FromMilliseconds(220);
    private static readonly TimeSpan Out = TimeSpan.FromMilliseconds(140);
    private const double CardScale = 0.96;
    private static readonly ConditionalWeakTable<Control, CancellationTokenSource> Running = [];

    /// <summary>Fades the control in every time it becomes visible.</summary>
    public static readonly AttachedProperty<bool> FadesInProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("FadesIn", typeof(Motion));

    public static bool GetFadesIn(Control c) => c.GetValue(FadesInProperty);
    public static void SetFadesIn(Control c, bool value) => c.SetValue(FadesInProperty, value);

    static Motion() => Visual.IsVisibleProperty.Changed.AddClassHandler<Control>((c, e) =>
    {
        if (GetFadesIn(c) && e.NewValue is true) FadeIn(c);
    });

    /// <summary>From nothing to the opacity the control has anyway (which the animation leaves alone).</summary>
    public static void FadeIn(Control c)
    {
        if (!c.IsLoaded) return; // the first time the page is shown
        if (Running.TryGetValue(c, out var earlier)) earlier.Cancel(); // and the opacity is its own again
        var cancel = new CancellationTokenSource();
        Running.AddOrUpdate(c, cancel);
        _ = Animate(In, FillMode.None, [Set(Visual.OpacityProperty, 0)], [Set(Visual.OpacityProperty, c.Opacity)]).RunAsync(c, cancel.Token);
    }

    /// <summary>A dialog's card comes up growing a little, its backdrop fading in with it.</summary>
    public static void Open(Control card, Control backdrop)
    {
        _ = Animate(In, FillMode.None, Card(0, CardScale), Card(1, 1)).RunAsync(card);
        _ = Animate(In, FillMode.None, [Set(Visual.OpacityProperty, 0)], [Set(Visual.OpacityProperty, 1)]).RunAsync(backdrop);
    }

    /// <summary>The way back; the card and the backdrop stay unseen at the end, to be taken away.</summary>
    public static Task CloseAsync(Control card, Control backdrop) => Task.WhenAll(
        Animate(Out, FillMode.Forward, Card(1, 1), Card(0, CardScale)).RunAsync(card),
        Animate(Out, FillMode.Forward, [Set(Visual.OpacityProperty, 1)], [Set(Visual.OpacityProperty, 0)]).RunAsync(backdrop));

    private static Setter[] Card(double opacity, double scale) =>
        [Set(Visual.OpacityProperty, opacity), Set(ScaleTransform.ScaleXProperty, scale), Set(ScaleTransform.ScaleYProperty, scale)];

    private static Setter Set(AvaloniaProperty property, double value) => new(property, value);

    private static Animation Animate(TimeSpan duration, FillMode fill, Setter[] from, Setter[] to)
    {
        var (first, last) = (new KeyFrame { Cue = new Cue(0) }, new KeyFrame { Cue = new Cue(1) });
        first.Setters.AddRange(from);
        last.Setters.AddRange(to);
        return new Animation { Duration = duration, Easing = new CubicEaseOut(), FillMode = fill, Children = { first, last } };
    }
}

/// <summary>As tall as its child, but a new height is reached gradually, so what stands below glides instead of jumping.</summary>
public sealed class GlidingHeight : GlidingSize
{
    protected override bool Sideways => false;
}

/// <summary>As wide as its child, but a new width is reached gradually, so what stands beside it glides instead of jumping.</summary>
public sealed class GlidingWidth : GlidingSize
{
    protected override bool Sideways => true;
}

/// <summary>
/// Takes the size of its child gradually, in one direction. A change across it (a resized window) or coming back
/// into view takes effect at once.
/// </summary>
public abstract class GlidingSize : Decorator
{
    private static readonly TimeSpan Glide = TimeSpan.FromMilliseconds(240);

    private double _shown = double.NaN, _from, _to, _across;
    private Size _available;
    private TimeSpan? _start;
    private bool _gliding, _stepping;

    private const int StepsToSettle = 4;
    private int _steps;

    protected abstract bool Sideways { get; }

    private double Along(Size size) => Sideways ? size.Width : size.Height;
    private double Across(Size size) => Sideways ? size.Height : size.Width;
    private Size WithAlong(Size size, double along) => Sideways ? size.WithWidth(along) : size.WithHeight(along);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty) _shown = double.NaN;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _shown = double.NaN; // moved elsewhere (a phone's layout): starts afresh there
        SetGliding(false);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_gliding && _stepping)
        {
            _stepping = false;
            // what has just been shown for the first time is complete only a frame or two later: the goal may still move
            if (_steps <= StepsToSettle) _to = Along(base.MeasureOverride(_available));
            return Squeezed();
        }
        var size = base.MeasureOverride(availableSize);
        if (double.IsNaN(_shown) || Across(availableSize) != _across || TopLevel.GetTopLevel(this) is not { } top)
        {
            _shown = _to = Along(size);
            SetGliding(false);
        }
        else if (Math.Abs(Along(size) - _to) > 0.5)
        {
            // a panel deep inside may not have reported its new size yet, and asked with the same room it repeats the old
            // one; asked with another room first, it measures anew. Else the way would end short of the goal and a second,
            // smaller move would follow
            base.MeasureOverride(WithAlong(availableSize, _shown));
            size = base.MeasureOverride(availableSize);
            (_from, _to, _start, _steps) = (_shown, Along(size), null, 0);
            if (!_gliding) top.RequestAnimationFrame(Step);
            SetGliding(true);
        }
        _stepping = false;
        (_available, _across) = (availableSize, Across(availableSize));
        return _gliding ? Squeezed() : size;
    }

    /// <summary>The child laid out in the size of this moment: its panels really are that big, edges and all.</summary>
    private Size Squeezed() => WithAlong(base.MeasureOverride(WithAlong(_available, _shown)), _shown);

    private void Step(TimeSpan now)
    {
        if (!_gliding) return;
        var t = Math.Min(1, (now - (_start ??= now)) / Glide);
        _steps++;
        _shown = _from + (_to - _from) * (1 - Math.Pow(1 - t, 3)); // eases out
        if (t >= 1 || TopLevel.GetTopLevel(this) is not { } top) SetGliding(false);
        else top.RequestAnimationFrame(Step);
        _stepping = _gliding; // the last step asks the child again what it wants
        InvalidateMeasure();
    }

    /// <summary>Clips only on the way (the panels' shadows reach outside); ":gliding" lets styles hide scroll bars meanwhile.</summary>
    private void SetGliding(bool gliding)
    {
        _gliding = gliding;
        ClipToBounds = gliding && !Sideways; // sideways the contents are clipped within their frame
        PseudoClasses.Set(":gliding", gliding);
    }
}
