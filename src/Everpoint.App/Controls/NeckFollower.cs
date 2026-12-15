using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Everpoint.App.Controls;

/// <summary>
/// Keeps a neck that is wider than the screen (a phone) moving with the music: it glides to the chosen shape
/// and to the note that plays when they are out of sight. A swipe by hand pauses it for a few seconds, so it
/// never pulls the neck out of the player's fingers. Does nothing while the whole neck fits.
/// </summary>
public sealed class NeckFollower
{
    private static readonly TimeSpan Glide = TimeSpan.FromMilliseconds(320);
    private static readonly TimeSpan HandsOff = TimeSpan.FromSeconds(4);
    private const double Margin = 56; // keep notes this far from the edges

    private readonly ScrollViewer _scroller;
    private readonly FretboardView _board;
    private readonly Func<bool> _enabled;
    private readonly DispatcherTimer _timer;
    private double _from, _to;
    private DateTime _glideStart, _touchedAt = DateTime.MinValue;
    private bool _gliding;

    public NeckFollower(ScrollViewer scroller, FretboardView board, Func<bool> enabled)
    {
        _scroller = scroller;
        _board = board;
        _enabled = enabled;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => Step());

        // the neck fills the scroller's width, or more when that is too thin for a finger
        scroller.SizeChanged += (_, e) =>
        {
            board.ViewportWidth = e.NewSize.Width;
            Dispatcher.UIThread.Post(FollowShape, DispatcherPriority.Background); // a neck that just became wider than the screen
        };

        board.PropertyChanged += (_, e) =>
        {
            if (e.Property == FretboardView.DotsProperty)
                Dispatcher.UIThread.Post(FollowShape, DispatcherPriority.Background);
            else if (e.Property == FretboardView.SoundingProperty)
                Dispatcher.UIThread.Post(FollowSounding, DispatcherPriority.Background);
        };

        // a swipe or the wheel by hand: hands off for a while
        scroller.ScrollChanged += (_, e) =>
        {
            // a layout that changed (another window size) moves it too: that is nobody's hand
            if (!_gliding && e.OffsetDelta.X != 0 && e.ExtentDelta.X == 0 && e.ViewportDelta.X == 0) _touchedAt = DateTime.UtcNow;
        };
        scroller.AddHandler(InputElement.PointerWheelChangedEvent, (_, _) => HandOver(), RoutingStrategies.Tunnel, handledEventsToo: true);
        scroller.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (e.Pointer.Type == PointerType.Touch) HandOver();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private bool Scrolls => _scroller.Extent.Width > _scroller.Viewport.Width + 1;

    private bool MayMove => _enabled() && Scrolls && DateTime.UtcNow - _touchedAt > HandsOff;

    private void HandOver()
    {
        _touchedAt = DateTime.UtcNow;
        StopGlide();
    }

    /// <summary>The chosen shape: brought into view whole if it fits, otherwise its start.</summary>
    private void FollowShape()
    {
        if (!MayMove || _board.Dots is not { Count: > 0 } dots) return;
        var shape = dots.Where(d => !d.IsGhost).ToList();
        if (shape.Count == 0) return;
        var left = shape.Min(d => _board.FretCenterX(d.Fret));
        var right = shape.Max(d => _board.FretCenterX(d.Fret));
        Reveal(left, right);
    }

    /// <summary>The note (or chord) that just sounded.</summary>
    private void FollowSounding()
    {
        if (!MayMove || _board.Sounding is not { } sounding) return;
        var left = sounding.Strings.Min(s => _board.FretCenterX(s.Fret));
        var right = sounding.Strings.Max(s => _board.FretCenterX(s.Fret));
        Reveal(left, right);
    }

    private void Reveal(double left, double right)
    {
        var view = _scroller.Viewport.Width;
        var at = _gliding ? _to : _scroller.Offset.X;
        if (left >= at + Margin && right <= at + view - Margin) return; // already in sight

        // in the middle when it fits; a shape too wide for the screen shows from its start
        var target = right - left <= view - 2 * Margin ? (left + right - view) / 2 : left - Margin;
        GlideTo(Math.Clamp(target, 0, Math.Max(0, _scroller.Extent.Width - view)));
    }

    private void GlideTo(double x)
    {
        _from = _scroller.Offset.X;
        _to = x;
        if (Math.Abs(_to - _from) < 1) return;
        _glideStart = DateTime.UtcNow;
        _gliding = true;
        _timer.Start();
    }

    private void Step()
    {
        var t = Math.Min(1, (DateTime.UtcNow - _glideStart) / Glide);
        var eased = 1 - Math.Pow(1 - t, 3); // eases out
        _scroller.Offset = new Vector(_from + (_to - _from) * eased, _scroller.Offset.Y);
        if (t >= 1) StopGlide();
    }

    private void StopGlide()
    {
        _timer.Stop();
        _gliding = false;
    }
}
