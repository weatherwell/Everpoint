using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Core.Import;

/// <summary>
/// How loud each part of the band plays: every part is listened to (a few short excerpts, rendered off-line) and
/// turned to a set distance below the part on the neck, whatever the tone, strummed chords or a single-note line.
/// </summary>
public static class BandBalance
{
    private const int Excerpts = 6;
    private const int OnsetsPerExcerpt = 6;
    private const double ExcerptSeconds = 1.5;

    /// <summary>What a part is heard against when the main part is empty: an average guitar part.</summary>
    private const double TypicalLevel = 0.09;

    // measured once per part and tone, forgotten together with the part
    private static readonly ConditionalWeakTable<object, ConcurrentDictionary<string, double>> Measured = [];

    /// <summary>How far under the main part a kind of part sits, as a factor (0.4 = −8 dB).</summary>
    public static double Under(BackingKind kind) => kind switch
    {
        BackingKind.Guitar => 0.40,
        BackingKind.Bass => 0.45,
        BackingKind.Drums => 0.65, // the groove: the part you play along to
        BackingKind.Melody => 0.55, // the voice of a written song: over the band, a little under the guitar
        _ => 0.28,
    };

    /// <summary>The factor a part's sound is multiplied by when it plays along with <paramref name="main"/>.</summary>
    public static float Gain(BackingTrack track, Phrase main, Instrument tone)
    {
        var mainLevel = Level(main, tone, () => Events(main));
        var level = Level(track, tone, () => track.Events(main, 0).ToList(), track.InstrumentFor(tone));
        if (level <= 0) return 0;
        return (float)Math.Clamp((mainLevel > 0 ? mainLevel : TypicalLevel) * Under(track.Kind) / level, 0.02, 4);
    }

    private static double Level(object part, Instrument tone, Func<IReadOnlyList<(double Seconds, PlayedNote Note)>> events, Instrument? sound = null) =>
        Measured.GetOrCreateValue(part).GetOrAdd(tone.Id, _ => Loudness(events(), sound ?? tone));

    private static List<(double, PlayedNote)> Events(Phrase phrase)
    {
        var events = new List<(double, PlayedNote)>();
        var starts = phrase.StepStarts();
        for (var i = 0; i < phrase.Steps.Count; i++)
        {
            var step = phrase.Steps[i];
            if (step.Tied || step.IsRest) continue;
            var seconds = phrase.SecondsAt(starts[i]);
            var hold = (int)Math.Round((phrase.SecondsAt(starts[i] + step.Duration.Value) - seconds) * 1000);
            events.AddRange(step.Notes.Select(n => (seconds, new PlayedNote(Note.FrequencyOfMidi(n.Midi), n.StringIndex, hold, n.Style, Technique: n.Technique))));
        }
        return events;
    }

    /// <summary>Average loudness while the part plays, from excerpts spread over it (0 for an empty part).</summary>
    public static double Loudness(IReadOnlyList<(double Seconds, PlayedNote Note)> events, Instrument sound)
    {
        var onsets = events.Select(e => e.Seconds).Distinct().Order().ToList();
        if (onsets.Count == 0) return 0;
        double energy = 0, seconds = 0;
        for (var k = 0; k < Excerpts; k++)
        {
            var first = (int)((long)k * Math.Max(0, onsets.Count - OnsetsPerExcerpt) / (Excerpts - 1));
            if (k > 0 && onsets.Count <= OnsetsPerExcerpt) break; // all of it heard already
            var from = onsets[first];
            var until = from + ExcerptSeconds;
            if (first + OnsetsPerExcerpt < onsets.Count) until = Math.Min(until, onsets[first + OnsetsPerExcerpt]);
            var renderer = new WaveRenderer(k + 1, sound);
            foreach (var (at, note) in events)
                if (at >= from - 1e-9 && at < until - 1e-9)
                {
                    var left = (int)((until - at) * 1000);
                    var ring = note.Style is { LetRing: true };
                    renderer.PlayAt(at - from, note with
                    {
                        HoldMs = Math.Max(20, ring ? left : Math.Min(note.HoldMs, left)),
                        Style = ring ? note.Style! with { LetRing = false } : note.Style,
                    });
                }
            var (e, s) = Energy(new WaveStream(renderer, loop: false), until - from);
            energy += e;
            seconds += s;
        }
        return seconds > 0 ? Math.Sqrt(energy / seconds) : 0;
    }

    /// <summary>Energy of the audible moments (the pauses don't count), without the deep bass the ear hardly hears as loud.</summary>
    private static (double Energy, double Seconds) Energy(WaveStream stream, double length)
    {
        const int block = WaveRenderer.SampleRate / 20;
        var keep = Math.Exp(-2 * Math.PI * 120 / WaveRenderer.SampleRate);
        var piece = new float[block];
        var blocks = new List<double>();
        double last = 0, high = 0;
        for (var t = 0.0; t < length && stream.Read(piece) > 0; t += 0.05)
        {
            var sum = 0.0;
            foreach (var x in piece)
            {
                high = keep * (high + x - last);
                last = x;
                sum += high * high;
            }
            blocks.Add(sum / block);
        }
        var audible = blocks.Where(b => b > 0 && b > blocks.Max() * 0.003).ToList();
        return (audible.Sum() * 0.05, audible.Count * 0.05);
    }
}
