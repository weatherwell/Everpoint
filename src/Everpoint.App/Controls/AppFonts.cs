using Avalonia.Media;

namespace Everpoint.App.Controls;

/// <summary>The font of the labels drawn by hand (neck, tab strip): the system font on the desktop; the browser has
/// none of its own, so there it is Inter, the font the rest of the app uses.</summary>
public static class AppFonts
{
    public static FontFamily Labels { get; } = OperatingSystem.IsBrowser() ? new FontFamily("fonts:Inter#Inter") : FontFamily.Default;
}
