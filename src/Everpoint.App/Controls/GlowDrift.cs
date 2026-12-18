using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Everpoint.App.Controls;

/// <summary>
/// The background's glows drift and breathe, each on its own cycle of about a minute: too slowly to draw the eye. The
/// whole window is drawn again for each move, so they move twice a second (a third of a pixel at most) and stand still
/// while music plays, when the neck and the tab are drawn many times a second and must stay cheap.
/// </summary>
public static class GlowDrift
{
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(500);

    // seconds per cycle, how far it goes (px), how much bigger it gets, how much fainter
    private static readonly (double Period, double X, double Y, double Grow, double Fade)[] Ways =
    [
        (106, -26, -30, 0.07, 0.18), (134, 30, 18, 0.06, 0.15), (118, -36, 24, 0.07, 0.2), (142, 34, -18, 0.06, 0.18), (94, 26, 16, 0.08, 0.2),
    ];

    /// <param name="still">True while they should stand still.</param>
    public static void Start(Panel backdrop, Func<bool> still)
    {
        var glows = backdrop.Children.OfType<Border>().ToArray();
        var moves = glows.Select(g =>
        {
            var (scale, shift) = (new ScaleTransform(), new TranslateTransform());
            g.RenderTransform = new TransformGroup { Children = { scale, shift } };
            return (scale, shift);
        }).ToArray();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new DispatcherTimer(Tick, DispatcherPriority.Background, (_, _) =>
        {
            if (!backdrop.IsEffectivelyVisible || still())
            {
                clock.Stop(); // and go on from the same place
                return;
            }
            clock.Start();
            var seconds = clock.Elapsed.TotalSeconds;
            for (var i = 0; i < glows.Length; i++)
            {
                var way = Ways[i % Ways.Length];
                var phase = (1 - Math.Cos(2 * Math.PI * seconds / way.Period)) / 2; // 0 → 1 → 0, gently at both ends
                var (scale, shift) = moves[i];
                scale.ScaleX = scale.ScaleY = 1 + way.Grow * phase;
                shift.X = way.X * phase;
                shift.Y = way.Y * phase;
                glows[i].Opacity = 1 - way.Fade * phase;
            }
        });
        timer.Start();
    }
}
