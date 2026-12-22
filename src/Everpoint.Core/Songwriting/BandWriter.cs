using Everpoint.Core.Import;
using Everpoint.Core.Localization;
using Everpoint.Core.Model;

namespace Everpoint.Core.Songwriting;

/// <summary>
/// The band around a written guitar part: the most ordinary drum beats of the style, a bass that keeps to the
/// chords' roots without standing out, and a simple melody on a wide synth where a voice would sing: question and
/// answer in the pentatonic scale in the verse, a short hook of a few long notes in the chorus.
/// </summary>
internal static class BandWriter
{
    private const double Sixteenth = 1 / 16.0;

    public static IReadOnlyList<BackingTrack> Write(SongStyle style, IReadOnlyList<PlannedBar> bars, Random random) =>
    [
        new(Loc.Get("Create_TrackDrums"), BackingKind.Drums, Drums(style, bars), 1),
        new(Loc.Get("Create_TrackBass"), BackingKind.Bass, Bass(style, bars), 2),
        new(Loc.Get("Create_TrackMelody"), BackingKind.Melody, Melody(style, bars, random), 3),
    ];

    // ---- Drums (General MIDI numbers) ----

    private const int Kick = 36, Snare = 38, SideStick = 37, Hat = 42, Ride = 51, Crash = 49, HighTom = 48, MidTom = 45, LowTom = 43;

    /// <summary>A beat: for each drum the sixteenths it is struck on ('x').</summary>
    private sealed record Groove(string Kick, string Snare, string Cymbal, int CymbalDrum = Hat, int SnareDrum = Snare);

    private static readonly Groove RockBeat = new("x-------x-x-----", "----x-------x---", "x-x-x-x-x-x-x-x-");
    private static readonly Groove RockChorus = new("x-------x-x-----", "----x-------x---", "x-x-x-x-x-x-x-x-", Ride);
    private static readonly Groove EighthKicks = new("x-x-x-x-x-x-x-x-", "----x-------x---", "x-x-x-x-x-x-x-x-");
    private static readonly Groove GallopKicks = new("x-xxx-xxx-xxx-xx", "----x-------x---", "x---x---x---x---");
    private static readonly Groove MetalChorus = new("x-x-x-x-x-x-x-x-", "----x-------x---", "x---x---x---x---", Crash);
    private static readonly Groove Skank = new("x---x---x---x---", "--x---x---x---x-", "x-x-x-x-x-x-x-x-");
    private static readonly Groove SoftVerse = new("x-------x-------", "----x-------x---", "x-x-x-x-x-x-x-x-", Hat, SideStick);
    private static readonly Groove SoftChorus = new("x-------x-x-----", "----x-------x---", "x-x-x-x-x-x-x-x-", Ride);
    private static readonly Groove Silent = new("x---------------", "----------------", "----------------", Crash);

    private static Groove GrooveFor(SongStyle style, PlannedBar bar) => bar.Texture switch
    {
        Texture.Ring => Silent,
        Texture.Gallop => GallopKicks,
        _ when style.OpenChords => bar.Kind is SongSectionKind.Chorus or SongSectionKind.Bridge ? SoftChorus : SoftVerse,
        Texture.PowerChords when style.Genre == "Metal" => MetalChorus,
        Texture.PowerChords => RockChorus,
        Texture.Pedal or Texture.Riff when style.Key == "HeavierMetal" => Skank,
        Texture.Pedal or Texture.Riff when style.Genre == "Metal" => EighthKicks,
        _ => RockBeat,
    };

    private static List<BackingHit> Drums(SongStyle style, IReadOnlyList<PlannedBar> bars)
    {
        var hits = new List<BackingHit>();
        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var groove = GrooveFor(style, bar);
            // the last bar of a section rolls into the next one: snare and toms down over beats 3 and 4
            var fill = bar.IsLastInSection && !bar.IsLast && bar.SectionBars > 1;
            var until = fill ? 8 : 16;
            for (var x = 0; x < until; x++)
            {
                if (groove.Kick[x] == 'x') hits.Add(Hit(i, x, Kick));
                if (groove.Snare[x] == 'x') hits.Add(Hit(i, x, groove.SnareDrum));
                // a new section (and the song's first bar) opens with a crash instead of the hat
                if (x == 0 && (bar.IsFirstInSection || bar.IsLast)) hits.Add(Hit(i, 0, Crash, 4));
                else if (groove.Cymbal[x] == 'x') hits.Add(Hit(i, x, groove.CymbalDrum));
            }
            if (fill)
            {
                int[] roll = [Snare, Snare, HighTom, HighTom, MidTom, MidTom, LowTom, LowTom];
                for (var x = 0; x < 8; x++) hits.Add(Hit(i, 8 + x, roll[x]));
            }
        }
        return hits;
    }

    private static BackingHit Hit(int bar, int sixteenth, int drum, int length = 1) =>
        new(bar + sixteenth * Sixteenth, length * Sixteenth, drum, -1);

    // ---- Bass: the chord's root, low; eighths under heavy guitars, root and fifth under open chords ----

    private static List<BackingHit> Bass(SongStyle style, IReadOnlyList<PlannedBar> bars)
    {
        var hits = new List<BackingHit>();
        var tonicPc = NoteNames.Mod12(style.TonicMidi);
        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var root = BassNote(tonicPc + bar.Chord.Semitones);
            var fifth = root + 7;
            if (bar.Texture == Texture.Ring) { hits.Add(Note(i, 0, 16, root)); continue; }
            if (style.OpenChords)
            {
                // half notes root and fifth in the verse, a walking quarter feel in the chorus
                var chorus = bar.Kind is SongSectionKind.Chorus or SongSectionKind.Bridge;
                (int At, int Length, int Midi)[] notes = chorus
                    ? [(0, 4, root), (4, 4, root), (8, 4, fifth), (12, 4, root)]
                    : [(0, 8, root), (8, 8, fifth)];
                foreach (var (at, length, midi) in notes) hits.Add(Note(i, at, length, midi));
                continue;
            }
            var pattern = bar.Texture == Texture.Gallop ? "x-xxx-xxx-xxx-xx" : "x-x-x-x-x-x-x-x-";
            var held = bar.Texture == Texture.PowerChords ? "x-------x-------" : pattern; // under ringing chords: long notes
            foreach (var (at, length) in Runs(held)) hits.Add(Note(i, at, length, root));
        }
        return hits;
    }

    /// <summary>A pitch class as a bass note: from E1 (28) up to D#2.</summary>
    private static int BassNote(int pitchClass) => 28 + NoteNames.Mod12(pitchClass - 4);

    private static BackingHit Note(int bar, int sixteenth, int length, int midi) =>
        new(bar + sixteenth * Sixteenth, length * Sixteenth * 0.92, midi, 0);

    /// <summary>The notes of a pattern: where each starts and how many sixteenths it lasts.</summary>
    private static IEnumerable<(int At, int Length)> Runs(string pattern)
    {
        for (var i = 0; i < pattern.Length;)
        {
            if (pattern[i] != 'x') { i++; continue; }
            var j = i + 1;
            while (j < pattern.Length && pattern[j] == '-') j++;
            yield return (i, j - i);
            i = j;
        }
    }

    // ---- Melody: where a voice would sing ----

    // rhythms of one bar: 'x' a note, '-' held, '.' silent
    private static readonly string[] VerseRhythms =
        ["x-x-x---x-x-....", "..x-x-x-x---x---", "x---x-x-x-------", "x-x-x-x-x---....", "..x-x-x---x-x---", "x-----x-x-x-....", "x-x---x-x-x-x---"];
    private static readonly string[] HookRhythms = ["x---x---x-------", "x-----x-x-------", "x---x-----x-----", "x-x-x-----------"];
    private static readonly string[] HookEndings = ["x---------------", "x-x-x-----------", "..x-x-x---------"];

    private static List<BackingHit> Melody(SongStyle style, IReadOnlyList<PlannedBar> bars, Random random)
    {
        var hits = new List<BackingHit>();
        var tonicPc = NoteNames.Mod12(style.TonicMidi);
        var minor = SongBuilder.IsMinor(style);
        int[] steps = minor ? [0, 3, 5, 7, 10] : [0, 2, 4, 7, 9];
        // the pentatonic scale over two octaves, from the tonic around middle E (64) where a voice sits
        var home = 64 + NoteNames.Mod12(tonicPc - 4);
        if (home > 68) home -= 12;
        var scale = Enumerable.Range(-1, 3).SelectMany(o => steps.Select(s => home + 12 * o + s)).Where(m => m >= home - 5 && m <= home + 14).ToList();
        var tonicAt = scale.IndexOf(home);

        // the chorus hook: a few notes, the same every time it comes, high and long
        var hookRhythm = HookRhythms[random.Next(HookRhythms.Length)];
        var hookEnding = HookEndings[random.Next(HookEndings.Length)];
        var hook = Enumerable.Range(0, 3).Select(_ => tonicAt + 2 + random.Next(4)).ToArray();
        var verseRhythms = (VerseRhythms[random.Next(VerseRhythms.Length)], VerseRhythms[random.Next(VerseRhythms.Length)]);

        var at = tonicAt + 2;
        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            if (bar.Kind is SongSectionKind.Intro or SongSectionKind.Outro || bar.IsLast) continue;
            var chordTones = bar.Chord.PitchClasses(tonicPc);
            var answer = bar.InSection % 2 == 1; // bars in pairs: a question, then its answer
            if (bar.Kind == SongSectionKind.Chorus)
            {
                var rhythm = answer ? hookEnding : hookRhythm;
                var n = 0;
                foreach (var (x, length) in Runs(rhythm))
                {
                    var degree = answer && n == Runs(rhythm).Count() - 1
                        ? (bar.InSection / 2 % 2 == 1 ? tonicAt : tonicAt + 2) // every second time the hook comes home to the tonic
                        : hook[n % hook.Length] - (answer ? 1 : 0);
                    hits.Add(Sung(i, x, length, scale[Math.Clamp(degree, 0, scale.Count - 1)], chordTones, scale, x % 8 == 0));
                    n++;
                }
                continue;
            }
            // verse (and bridge): small steps through the scale; the question ends up in the air, the answer on a chord's root
            var notes = Runs(answer ? verseRhythms.Item2 : verseRhythms.Item1).ToList();
            for (var k = 0; k < notes.Count; k++)
            {
                var (x, length) = notes[k];
                at = Math.Clamp(at + random.Next(-2, 3), 1, scale.Count - 3);
                var midi = scale[at];
                if (k == notes.Count - 1)
                    midi = answer ? Nearest(scale, midi, m => NoteNames.Mod12(m) == chordTones[0]) : Nearest(scale, midi, m => !chordTones.Contains(NoteNames.Mod12(m)));
                hits.Add(Sung(i, x, length, midi, chordTones, scale, strong: k > 0 && k < notes.Count - 1 && x % 8 == 0));
                at = scale.IndexOf(midi) is >= 0 and var found ? found : at;
            }
        }
        return hits;
    }

    /// <summary>A sung note; on a strong beat it moves to the nearest note of the chord so the melody sits on the harmony.</summary>
    private static BackingHit Sung(int bar, int sixteenth, int length, int midi, IReadOnlyList<int> chordTones, IReadOnlyList<int> scale, bool strong)
    {
        if (strong) midi = Nearest(scale, midi, m => chordTones.Contains(NoteNames.Mod12(m)));
        return new BackingHit(bar + sixteenth * Sixteenth, length * Sixteenth * 0.9, midi, 0);
    }

    private static int Nearest(IReadOnlyList<int> scale, int midi, Func<int, bool> fits) =>
        scale.Where(fits).OrderBy(m => Math.Abs(m - midi)).Cast<int?>().FirstOrDefault() ?? midi;
}
