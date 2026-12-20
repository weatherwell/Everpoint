using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

namespace Everpoint.Browser.Services;

/// <summary>The page's sound (wwwroot/audio.js): short sounds whole on named channels, a song piece by piece.</summary>
internal static partial class WebAudio
{
    public const string Module = "everpoint-audio";

    public static Task LoadAsync() => JSHost.ImportAsync(Module, BrowserFiles.Fresh("../audio.js"));

    [JSImport("play", Module)]
    private static partial double Play(string channel, [JSMarshalAs<JSType.MemoryView>] Span<byte> samples, bool loop);

    /// <summary>Plays the samples on the channel (replacing what it played); returns their length in seconds.</summary>
    public static double Play(string channel, short[] samples, bool loop = false) =>
        Play(channel, MemoryMarshal.AsBytes(samples.AsSpan()), loop);

    [JSImport("stop", Module)] public static partial void Stop(string channel);

    [JSImport("clickIn", Module)]
    private static partial void ClickIn([JSMarshalAs<JSType.MemoryView>] Span<byte> samples, double delay);

    /// <summary>A click in so many seconds (over the original recording).</summary>
    public static void ClickIn(short[] samples, double delay) => ClickIn(MemoryMarshal.AsBytes(samples.AsSpan()), delay);

    [JSImport("clicksStop", Module)] public static partial void StopClicks();

    [JSImport("volume", Module)] public static partial void SetVolume(double volume);

    /// <summary>A new song from a sample on, replacing the one playing; its sound follows in pieces (<see cref="PushSong"/>).</summary>
    [JSImport("songStart", Module)] public static partial void StartSong(double fromSample, bool paused);

    [JSImport("songPush", Module)]
    private static partial void PushSong([JSMarshalAs<JSType.MemoryView>] Span<byte> samples, double fromSample);

    /// <summary>The next piece: it sounds right after the one before.</summary>
    public static void PushSong(Span<float> samples, double fromSample) => PushSong(MemoryMarshal.AsBytes(samples), fromSample);

    /// <summary>The last piece has been pushed.</summary>
    [JSImport("songEnd", Module)] public static partial void EndSong();
    /// <summary>Seconds of sound ready beyond what is heard now.</summary>
    [JSImport("songAhead", Module)] public static partial double SongAhead();
    /// <summary>The sample being heard now (a loop keeps counting); −1 without a song.</summary>
    [JSImport("songPosition", Module)] public static partial double SongPosition();
    /// <summary>The sample that will be heard when what is drawn now is seen: earlier over slow speakers (Bluetooth); −1 without a song.</summary>
    [JSImport("songPicture", Module)] public static partial double SongPicture();
    [JSImport("songIsPlaying", Module)] public static partial bool IsSongPlaying();
    [JSImport("songIsPaused", Module)] public static partial bool IsSongPaused();
    [JSImport("songPause", Module)] public static partial void PauseSong();
    [JSImport("songResume", Module)] public static partial void ResumeSong();
    [JSImport("songStop", Module)] public static partial void StopSong();

    [JSImport("countIn", Module)] private static partial double CountIn([JSMarshalAs<JSType.MemoryView>] Span<byte> samples);
    /// <summary>Plays a count-in; a paused song resumed just before it is over starts exactly at its end. Returns its length in seconds.</summary>
    public static double CountIn(short[] samples) => CountIn(MemoryMarshal.AsBytes(samples.AsSpan()));
    [JSImport("countInStop", Module)] public static partial void StopCountIn();
}
