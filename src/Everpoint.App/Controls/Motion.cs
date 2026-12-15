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

/// <summary>
/// As tall as its child, but a new height is reached gradually, so what stands below glides instead of jumping.
/// A new width (a resized window) or coming back into view takes effect at once.
/// </summary>
public sealed class GlidingHeight : Decorator
{
    private static readonly TimeSpan Glide = TimeSpan.FromMilliseconds(240);

    private double _shown = double.NaN, _from, _to, _width;
    private TimeSpan? _start;
    private bool _gliding, _stepping;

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
            return Squeezed();
        }
        var size = base.MeasureOverride(availableSize);
        if (double.IsNaN(_shown) || availableSize.Width != _width || TopLevel.GetTopLevel(this) is not { } top)
        {
            _shown = _to = size.Height;
            SetGliding(false);
        }
        else if (Math.Abs(size.Height - _to) > 0.5)
        {
            (_from, _to, _start) = (_shown, size.Height, null);
            if (!_gliding) top.RequestAnimationFrame(Step);
            SetGliding(true);
        }
        _stepping = false;
        _width = availableSize.Width;
        return _gliding ? Squeezed() : size;
    }

    /// <summary>The child laid out in the height of this moment: its panels really are that tall, lower edge and all.</summary>
    private Size Squeezed() => base.MeasureOverride(new Size(_width, _shown)).WithHeight(_shown);

    private void Step(TimeSpan now)
    {
        if (!_gliding) return;
        var t = Math.Min(1, (now - (_start ??= now)) / Glide);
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
        ClipToBounds = gliding;
        PseudoClasses.Set(":gliding", gliding);
    }
}
