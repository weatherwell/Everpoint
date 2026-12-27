using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Everpoint.App.Services;

namespace Everpoint.Browser.Services;

/// <summary>YouTube's player on the page (wwwroot/youtube.js).</summary>
internal sealed partial class YouTubePlayer : IVideoPlayer
{
    private const string Module = "everpoint-youtube";

    public static Task LoadAsync() => JSHost.ImportAsync(Module, BrowserFiles.Fresh("../youtube.js"));

    public YouTubePlayer() => Start(happened => Changed?.Invoke((VideoEvent)happened));

    public event Action<VideoEvent>? Changed;

    public void Load(string id) => LoadVideo(id);
    public void Remove() => RemoveVideo();
    public void Place(Rect player, Rect window, bool shown) =>
        Put(player.X, player.Y, player.Width, player.Height, window.X, window.Y, window.Width, window.Height, shown);
    public void Round(double radius) => RoundVideo(radius);
    public void Play() => PlayVideo();
    public void Pause() => PauseVideo();
    public void Seek(double seconds) => SeekVideo(seconds);
    public void SetRate(double rate) => Rate(rate);
    public double Time => TimeNow();
    public double Duration => DurationNow();
    public bool IsRunning => Running();

    [JSImport("start", Module)] private static partial void Start([JSMarshalAs<JSType.Function<JSType.Number>>] Action<int> changed);
    [JSImport("load", Module)] private static partial void LoadVideo(string id);
    [JSImport("remove", Module)] private static partial void RemoveVideo();
    [JSImport("round", Module)] private static partial void RoundVideo(double radius);
    [JSImport("play", Module)] private static partial void PlayVideo();
    [JSImport("pause", Module)] private static partial void PauseVideo();
    [JSImport("seek", Module)] private static partial void SeekVideo(double seconds);
    [JSImport("rate", Module)] private static partial void Rate(double rate);
    [JSImport("time", Module)] private static partial double TimeNow();
    [JSImport("duration", Module)] private static partial double DurationNow();
    [JSImport("running", Module)] private static partial bool Running();
    [JSImport("place", Module)]
    private static partial void Put(double x, double y, double width, double height, double left, double top, double windowWidth, double windowHeight, bool shown);
}
