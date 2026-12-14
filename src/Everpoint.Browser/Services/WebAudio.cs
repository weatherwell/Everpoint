using System.Runtime.InteropServices.JavaScript;

namespace Everpoint.Browser.Services;

/// <summary>The page's sound (wwwroot/audio.js): plays 16-bit samples on named channels through Web Audio.</summary>
internal static partial class WebAudio
{
    public const string Module = "everpoint-audio";

    public static Task LoadAsync() => JSHost.ImportAsync(Module, "../audio.js");

    [JSImport("play", Module)]
    private static partial double Play(string channel, [JSMarshalAs<JSType.MemoryView>] Span<byte> samples, bool loop,
        double offsetSeconds, bool paused);

    /// <summary>Plays the samples on the channel (replacing what it played); returns their length in seconds.</summary>
    public static double Play(string channel, short[] samples, bool loop = false, double offsetSeconds = 0, bool paused = false) =>
        Play(channel, System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()), loop, offsetSeconds, paused);

    /// <summary>Seconds from the start of what the channel plays; −1 when it plays nothing.</summary>
    [JSImport("position", Module)] public static partial double Position(string channel);
    [JSImport("isPlaying", Module)] public static partial bool IsPlaying(string channel);
    [JSImport("isPaused", Module)] public static partial bool IsPaused(string channel);
    [JSImport("pause", Module)] public static partial void Pause(string channel);
    [JSImport("resume", Module)] public static partial void Resume(string channel);
    [JSImport("seek", Module)] public static partial void Seek(string channel, double seconds);
    [JSImport("setLoop", Module)] public static partial void SetLoop(string channel, bool loop);
    [JSImport("stop", Module)] public static partial void Stop(string channel);
}
