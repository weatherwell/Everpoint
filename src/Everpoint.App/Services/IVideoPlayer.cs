using Avalonia;

namespace Everpoint.App.Services;

/// <summary>What happens in the player on the page, also when the user presses its own buttons.</summary>
public enum VideoEvent
{
    Playing, Paused, Ended,
    /// <summary>The browser lets the video start only by a press on the video itself.</summary>
    Blocked,
    /// <summary>Not found, private, or its owner doesn't allow it on other sites.</summary>
    Refused,
}

/// <summary>
/// YouTube's own player, shown on the page as it is. Only a browser has one: elsewhere the app does without.
/// </summary>
public interface IVideoPlayer
{
    /// <summary>Shows a video, ready to play from its start. Nothing is loaded from YouTube before the first call.</summary>
    void Load(string id);
    void Remove();

    /// <summary>Where on the page the player is, and the part of the page it may show in (it scrolls along with the rest).</summary>
    void Place(Rect player, Rect window, bool shown);

    /// <summary>The player's corners rounded off (0 = square): on the stage the video fills its rounded window.</summary>
    void Round(double radius) { }

    void Play();
    void Pause();
    void Seek(double seconds);
    void SetRate(double rate);

    /// <summary>The moment of the video being heard now, in its own seconds. Stands still while the video loads.</summary>
    double Time { get; }
    /// <summary>The video's length in seconds; 0 while it isn't known yet.</summary>
    double Duration => 0;
    /// <summary>Really running: not paused, not waiting for data.</summary>
    bool IsRunning { get; }

    event Action<VideoEvent>? Changed;
}
