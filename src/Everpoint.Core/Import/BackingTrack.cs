using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Core.Import;

/// <summary>What kind of part a backing track is: it decides the sound and how loud it sits under the main part.</summary>
public enum BackingKind { Guitar, Bass, Drums, Other, Melody }

/// <summary>One note of a backing part, in whole notes from the start of the song.</summary>
/// <param name="Midi">The pitch; for drums the General MIDI drum number (36 kick, 38 snare, 42 hi-hat…).</param>
public sealed record BackingHit(double StartWhole, double LengthWhole, int Midi, int StringIndex, NoteStyle? Style = null);

/// <summary>
/// Another track of the song (bass, drums, a second guitar, a melody), played quietly together with the part
/// on the neck, so practising feels like playing with the band. It isn't edited or drawn; it only sounds.
/// </summary>
/// <param name="index">The track's number in the song (-1 = not from a song).</param>
public sealed class BackingTrack(string name, BackingKind kind, IReadOnlyList<BackingHit> hits, int index = -1)
{
    public string Name { get; } = name;
    public int Index { get; } = index;
    public BackingKind Kind { get; } = kind;
    public IReadOnlyList<BackingHit> Hits { get; } = hits;

    /// <summary>The sound of the part: the bass and the drums have their own; guitars use the chosen tone.</summary>
    public Instrument InstrumentFor(Instrument guitarTone) => Kind switch
    {
        BackingKind.Bass => new BassGuitar(),
        BackingKind.Drums => new DrumKit(),
        BackingKind.Guitar => guitarTone,
        BackingKind.Melody => new SynthLead(), // a plain synth where a voice would sing
        _ => new SynthLead(),
    };

    /// <summary>
    /// Records the part of the track that falls into [<paramref name="fromWhole"/>, fromWhole + timing.Length) into a
    /// renderer, using the timing (tempo, speed) of the main part being played, which starts at fromWhole in the song.
    /// The renderer's timeline is made exactly as long as the main part's, so both loop together.
    /// </summary>
    public WaveRenderer Record(Phrase timing, double fromWhole, Instrument guitarTone, int seed = 1)
    {
        var renderer = new WaveRenderer(seed, InstrumentFor(guitarTone));
        foreach (var (seconds, note) in Events(timing, fromWhole)) renderer.PlayAt(seconds, note);
        renderer.ExtendTo(timing.SecondsAt(timing.Length));
        return renderer;
    }

    /// <summary>The notes of that part of the track with their moments in seconds.</summary>
    public IEnumerable<(double Seconds, PlayedNote Note)> Events(Phrase timing, double fromWhole)
    {
        var until = fromWhole + timing.Length;
        foreach (var hit in Hits)
        {
            if (hit.StartWhole < fromWhole - 1e-9) continue;
            if (hit.StartWhole >= until - 1e-9) break;
            var start = hit.StartWhole - fromWhole;
            var seconds = timing.SecondsAt(start);
            var holdMs = (int)Math.Round((timing.SecondsAt(Math.Min(start + hit.LengthWhole, timing.Length)) - seconds) * 1000);
            var style = Kind == BackingKind.Drums ? DrumStyle : hit.Style;
            var stringIndex = Kind == BackingKind.Drums ? -1 : hit.StringIndex; // a drum doesn't cut the previous hit
            yield return (seconds, new PlayedNote(Note.FrequencyOfMidi(hit.Midi), stringIndex, Math.Max(holdMs, 20), style));
        }
    }

    private static readonly NoteStyle DrumStyle = new(LetRing: true); // a cymbal rings on after a short note
}
