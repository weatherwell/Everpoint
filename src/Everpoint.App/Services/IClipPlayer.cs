using Avalonia;

namespace Everpoint.App.Services;

/// <summary>
/// Short videos of our own (with sound) in the guide, played by the page's own player over the app's picture. Only a
/// browser has one: elsewhere the guide shows the first frame.
/// </summary>
public interface IClipPlayer
{
    /// <summary>Puts clip <paramref name="id"/> (the file <paramref name="source"/>, next to the page) at <paramref name="here"/>,
    /// cut to <paramref name="window"/>, the part of the page it scrolls in; not shown, it is hidden and paused.</summary>
    void Place(int id, string source, Rect here, Rect window, bool shown);

    /// <summary>The clip is gone from the guide.</summary>
    void Remove(int id);
}
