using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.App.Services;

/// <summary>
/// A phrase's notes and those of the parts playing along with it, ready to stream: only their timing is worked out,
/// each note is synthesised when it is about to sound.
/// </summary>
public sealed class PhraseRecording(Phrase phrase, WaveRenderer main, IReadOnlyList<(WaveRenderer Renderer, float Gain)> backing)
{
    public Phrase Phrase { get; } = phrase;

    /// <summary>The part on the neck (silent for a backing track) with the metronome, if any.</summary>
    public WaveRenderer Main { get; } = main;

    public WaveStream Stream(bool loop, double startWhole = 0) => new(Main, loop, SampleAt(startWhole), backing);

    /// <summary>The sample at a position in whole notes (follows tempo changes).</summary>
    public int SampleAt(double whole) => (int)(Phrase.SecondsAt(whole) * WaveRenderer.SampleRate);

    /// <summary>Records everything at once.</summary>
    public static PhraseRecording Make(Phrase phrase, Instrument tone, bool? clicks, BackingPart? backing)
    {
        var main = MakeMain(phrase, tone, clicks, backing);
        return new PhraseRecording(phrase, main,
            [.. MainApart(phrase, tone, backing), .. backing is null ? [] : backing.Tracks.Select((_, i) => MakePart(phrase, tone, backing, i))]);
    }

    /// <summary>
    /// The same in short steps with a pause after each one, for the browser: it has a single thread, and the page
    /// must keep drawing meanwhile. Null when <paramref name="isWanted"/> says no (stopped or changed in the meantime).
    /// </summary>
    public static async Task<PhraseRecording?> MakeInStepsAsync(Phrase phrase, Instrument tone, bool? clicks, BackingPart? backing,
        Func<bool> isWanted)
    {
        var main = MakeMain(phrase, tone, clicks, backing);
        var parts = new List<(WaveRenderer, float)>(MainApart(phrase, tone, backing));
        for (var i = 0; i < (backing?.Tracks.Count ?? 0); i++)
        {
            await Task.Delay(1);
            if (!isWanted()) return null;
            parts.Add(MakePart(phrase, tone, backing!, i));
        }
        return new PhraseRecording(phrase, main, parts);
    }

    private static WaveRenderer MakeMain(Phrase phrase, Instrument tone, bool? clicks, BackingPart? backing)
    {
        var renderer = new WaveRenderer(Environment.TickCount, tone);
        if (backing is { MainMuted: true } || IsMainApart(backing)) renderer.ExtendTo(phrase.SecondsAt(phrase.Length)); // silent, same length
        else phrase.Play(renderer);
        if (clicks is { } accents) ClickTrackRenderer.AddPhraseClicks(renderer, phrase, accents);
        return renderer;
    }

    /// <summary>Your part at its own level is played as one more part, so the metronome keeps its own.</summary>
    private static bool IsMainApart(BackingPart? backing) => backing is { MainMuted: false } && Math.Abs(backing.MainVolume - 1) > 1e-3;

    private static IEnumerable<(WaveRenderer, float)> MainApart(Phrase phrase, Instrument tone, BackingPart? backing)
    {
        if (!IsMainApart(backing)) yield break;
        var renderer = new WaveRenderer(Environment.TickCount, tone);
        phrase.Play(renderer);
        yield return (renderer, backing!.MainVolume);
    }

    private static (WaveRenderer, float) MakePart(Phrase phrase, Instrument tone, BackingPart backing, int index)
    {
        var track = backing.Tracks[index];
        return (track.Record(phrase, backing.FromWhole, tone, Environment.TickCount + index),
            BandBalance.Gain(track, backing.Main ?? phrase, tone) * backing.Volume * (backing.Gains?.GetValueOrDefault(track.Index, 1) ?? 1));
    }
}
