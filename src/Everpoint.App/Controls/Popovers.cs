using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Transformation;
using Avalonia.Styling;

namespace Everpoint.App.Controls;

/// <summary>
/// Menus, popovers and drop-down lists come in rather than pop: a short fade, sliding a few pixels into place.
/// </summary>
public static class Popovers
{
    private static bool _wired;

    public static void Animate()
    {
        if (_wired) return;
        _wired = true;
        // shown again each time it opens: the popup puts it back on screen, and it is loaded once more
        Control.LoadedEvent.AddClassHandler<FlyoutPresenter>((c, _) => Appear(c), handledEventsToo: true);
        Control.LoadedEvent.AddClassHandler<MenuFlyoutPresenter>((c, _) => Appear(c), handledEventsToo: true);
        Control.LoadedEvent.AddClassHandler<ContextMenu>((c, _) => Appear(c), handledEventsToo: true);
        Control.LoadedEvent.AddClassHandler<Border>((c, _) => { if (c.Name == "PopupBorder") Appear(c); }, handledEventsToo: true);
    }

    private static readonly Animation In = new()
    {
        Duration = TimeSpan.FromMilliseconds(170),
        Easing = new CubicEaseOut(),
        Children =
        {
            new KeyFrame
            {
                Cue = new Cue(0),
                Setters = { new Setter(Visual.OpacityProperty, 0d), new Setter(Visual.RenderTransformProperty, TransformOperations.Parse("translateY(-6px) scale(0.98)")) },
            },
            new KeyFrame
            {
                Cue = new Cue(1),
                Setters = { new Setter(Visual.OpacityProperty, 1d), new Setter(Visual.RenderTransformProperty, TransformOperations.Parse("translateY(0px) scale(1)")) },
            },
        },
    };

    private static void Appear(Control control)
    {
        if (control.Classes.Contains("warming")) return; // built unseen ahead of time: nothing to show
        _ = In.RunAsync(control);
    }
}
