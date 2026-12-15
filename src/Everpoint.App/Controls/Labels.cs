using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Everpoint.App.Controls;

/// <summary>
/// Short texts drawn again and again (fret numbers, tab numbers, note names): shaped once, then only painted. Shaping
/// each one anew for every frame is what a phone spends most of its time on.
/// </summary>
internal static class Labels
{
    private const int Most = 600; // sizes follow the window: start over instead of growing for ever
    private static readonly Dictionary<(string, double, FontWeight, IBrush), TextLayout> Made = [];

    /// <param name="brush">One that stays the same object between frames, or an immutable one.</param>
    public static TextLayout Get(string text, double size, FontWeight weight, IBrush brush)
    {
        var key = (text, size, weight, brush);
        if (Made.TryGetValue(key, out var layout)) return layout;
        if (Made.Count >= Most) Made.Clear();
        return Made[key] = new TextLayout(text, new Typeface(AppFonts.Labels, FontStyle.Normal, weight), size, brush);
    }

    public static void DrawCentered(DrawingContext ctx, TextLayout label, Point center) =>
        label.Draw(ctx, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));

    /// <summary>One brush per colour, so that a label in it is found again.</summary>
    public static IBrush Brush(Color color)
    {
        if (Brushes.TryGetValue(color, out var brush)) return brush;
        if (Brushes.Count >= Most) Brushes.Clear();
        return Brushes[color] = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(color);
    }

    private static readonly Dictionary<Color, IBrush> Brushes = [];
}
