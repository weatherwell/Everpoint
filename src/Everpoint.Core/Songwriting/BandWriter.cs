using Everpoint.Core.Import;
using Everpoint.Core.Localization;
using Everpoint.Core.Model;

namespace Everpoint.Core.Songwriting;

/// <summary>
/// The band around a written guitar part: the most ordinary drum beats of the style, a bass that keeps to the
/// chords' roots without standing out, and a simple melody on a plain synth where a voice would sing. Arranged the way
/// songs build: the first verse starts thin (no bass, no snare), the end of a verse lifts towards the chorus (busier
/// hats, the melody higher), the chorus is fullest.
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

    private const int Kick = 36, Snare = 38, SideStick = 37, Clap = 39, Hat = 42, OpenHat = 46, China = 52, Ride = 51, Crash = 49, HighTom = 48, MidTom = 45, LowTom = 43;

    /// <summary>A beat: for each drum the sixteenths it is struck on ('x').</summary>
    private sealed record Groove(string Kick, string Snare, string Cymbal, int CymbalDrum = Hat, int SnareDrum = Snare);

    private static readonly Groove RockBeat = new("x-------x-x-----", "----x-------x---", "x-x-x-x-x-x-x-x-");
    private static readonly Groove BalladBeat = new("x------xx-------", "----x-------x---", "x-x-x-x-x-x-x-x-"); // the kick pushes into beat 3
    private static readonly Groove RockChorus = new("x-------x-x-----", "----x-------x---", "x-x-x-x-x-x-x-x-", Ride);
    private static readonly Groove EighthKicks = new("x-x-x-x-x-x-x-x-", "----x-------x---", "x-x-x-x-x-x-x-x-");
    private static readonly Groove GallopKicks = new("x-xxx-xxx-xxx-xx", "----x-------x---", "x---x---x---x---");
    private static readonly Groove MetalChorus = new("x-x-x-x-x-x-x-x-", "----x-------x---", "x---x---x---x---", Crash);
    private static readonly Groove Skank = new("x---x---x---x---", "--x---x---x---x-", "x-x-x-x-x-x-x-x-");
    private static readonly Groove SoftVerse = new("x-------x-------", "----x-------x---", "x-x-x-x-x-x-x-x-", Hat, SideStick);
    private static readonly Groove SoftChorus = new("x-------x-x-----", "----x-------x---", "x-x-x-x-x-x-x-x-", Ride);
    private static readonly Groove PopVerse = new("x---x---x---x---", "----x-------x---", "x-x-x-x-x-x-x-x-", Hat, Clap); // four on the floor, a clap
    private static readonly Groove PopChorus = new("x---x---x---x---", "----x-------x---", "--x---x---x---x-", OpenHat);
    private static readonly Groove HalfTime = new("x-----x---x-----", "--------x-------", "x---x---x---x---", China);
    private static readonly Groove Silent = new("x---------------", "----------------", "----------------", Crash);

    private static Groove GrooveFor(SongStyle style, PlannedBar bar) => bar.Texture switch
    {
        Texture.Ring => Silent,
        Texture.Gallop => GallopKicks,
        _ when style.Genre == "Pop" => bar.Kind is SongSectionKind.Chorus or SongSectionKind.Bridge ? PopChorus : PopVerse,
        _ when style.OpenChords => bar.Kind is SongSectionKind.Chorus or SongSectionKind.Bridge ? SoftChorus with { Kick = BalladBeat.Kick } : SoftVerse,
        Texture.PowerChords when style.Genre == "Metal" => MetalChorus,
        Texture.PowerChords => RockChorus,
        Texture.Pedal or Texture.Riff when style.Key == "HeavierMetal" => Skank,
        Texture.Pedal or Texture.Riff when style.Genre == "Metal" => EighthKicks,
        _ => bar.Section % 2 == 1 ? BalladBeat : RockBeat,
    };

    private static List<BackingHit> Drums(SongStyle style, IReadOnlyList<PlannedBar> bars)
    {
        var hits = new List<BackingHit>();
        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var groove = GrooveFor(style, bar);
            if (style.Genre != "Metal" && StartsThin(bars, i))
                groove = groove with { Snare = "----------------", CymbalDrum = Hat, Kick = style.Genre == "Pop" ? "x---x---x---x---" : "x-------x-------" };
            else if (style.Genre != "Metal" && LiftsToChorus(bars, i) && bar.Texture != Texture.Ring)
                groove = groove with { Cymbal = "xxxxxxxxxxxxxxxx", CymbalDrum = Hat }; // sixteenths on the hat: the chorus is coming
            // the last bar of a section rolls into the next one: snare and toms down over beats 3 and 4
            var breakdown = bar.Kind == SongSectionKind.Breakdown && bar.Texture != Texture.Ring;
            if (breakdown && style.Genre == "Metal")
                groove = HalfTime; // the metal breakdown: half time, heavy, the china on every beat
            else if (breakdown)
            {
                // everyone drops out; the last bar the snare climbs back in: eighths, then sixteenths
                if (bar.IsLastInSection && !bar.IsLast)
                    for (var x = 0; x < 16; x += x < 8 ? 2 : 1) hits.Add(Hit(i, x, Snare));
                continue;
            }
            var fill = bar.IsLastInSection && !bar.IsLast && bar.SectionBars > 1;
            if (fill && bar.Kind == SongSectionKind.PreChorus)
            {
                // a pre-chorus doesn't roll on the toms: it builds on the snare, eighths then sixteenths, under the hats
                for (var x = 0; x < 16; x += x < 8 ? 2 : 1) hits.Add(Hit(i, x, Snare));
                if (groove.Kick[0] == 'x') hits.Add(Hit(i, 0, Kick));
                continue;
            }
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
            if (style.Genre != "Metal" && StartsThin(bars, i)) continue; // the bass comes in halfway through the first verse
            if (bar.Kind == SongSectionKind.Breakdown)
            {
                if (style.Genre == "Metal") foreach (var (at, length) in Runs(HalfTime.Kick)) hits.Add(Note(i, at, length, root)); // with the kick
                else if (bar.InSection >= bar.SectionBars / 2) hits.Add(Note(i, 0, 16, root)); // a long note under the second half
                continue;
            }
            if (style.Genre == "Pop" && bar.Kind == SongSectionKind.Chorus)
            {
                // the pop push: the root, then the next chord comes an eighth early, on the "and" of four
                hits.Add(Note(i, 0, 6, root));
                hits.Add(Note(i, 6, 2, root));
                hits.Add(Note(i, 14, 2, i + 1 < bars.Count ? BassNote(tonicPc + bars[i + 1].Chord.Semitones) : root));
                continue;
            }
            if (style.OpenChords)
            {
                // half notes root and fifth in the verse, a walking quarter feel in the chorus
                var chorus = bar.Kind is SongSectionKind.Chorus or SongSectionKind.Bridge;
                (int At, int Length, int Midi)[] notes = chorus
                    ? [(0, 4, root), (4, 4, root), (8, 4, fifth), (12, 4, Approach(bars, i, tonicPc, root))]
                    : [(0, 8, root), (8, 8, fifth)];
                foreach (var (at, length, midi) in notes) hits.Add(Note(i, at, length, midi));
                continue;
            }
            if (style.Genre != "Metal" && i + 1 < bars.Count && bars[i + 1].Chord != bar.Chord && !bars[i + 1].IsLast)
            {
                // a rock bass holds the root and walks into the next chord on the last eighth, from a step below or above
                var next = BassNote(tonicPc + bars[i + 1].Chord.Semitones);
                var from = next > root ? next - 2 : next + 2;
                foreach (var (at, length) in Runs("x-x-x-x-x-x-x-")) hits.Add(Note(i, at, length, root));
                hits.Add(Note(i, 14, 2, from));
                continue;
            }
            var pattern = bar.Texture == Texture.Gallop ? "x-xxx-xxx-xxx-xx" : "x-x-x-x-x-x-x-x-";
            var held = bar.Texture == Texture.PowerChords ? "x-------x-------" : pattern; // under ringing chords: long notes
            foreach (var (at, length) in Runs(held)) hits.Add(Note(i, at, length, root));
        }
        return hits;
    }

    /// <summary>The first half of the song's first verse: the band hasn't all come in yet.</summary>
    private static bool StartsThin(IReadOnlyList<PlannedBar> bars, int i) =>
        bars[i] is { Kind: SongSectionKind.Verse } bar && bars.First(b => b.Kind == SongSectionKind.Verse).Section == bar.Section &&
        bar.InSection < bar.SectionBars / 2 && bar.SectionBars >= 4;

    /// <summary>The last two bars of a verse that leads into a chorus.</summary>
    private static bool LiftsToChorus(IReadOnlyList<PlannedBar> bars, int i)
    {
        var bar = bars[i];
        var next = i + bar.SectionBars - bar.InSection;
        if (bar.Kind == SongSectionKind.PreChorus) return true; // the whole pre-chorus is the climb
        return bar.Kind == SongSectionKind.Verse && bar.SectionBars >= 4 && bar.InSection >= bar.SectionBars - 2 &&
            next < bars.Count && bars[next].Kind == SongSectionKind.Chorus;
    }

    /// <summary>The last note of a bar: a step into the next chord's root when the chord changes, else the root again.</summary>
    private static int Approach(IReadOnlyList<PlannedBar> bars, int i, int tonicPc, int root)
    {
        if (i + 1 >= bars.Count || bars[i + 1].Chord == bars[i].Chord) return root;
        var next = BassNote(tonicPc + bars[i + 1].Chord.Semitones);
        return next > root ? next - 2 : next + 2;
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
    // Built the way a sung line is: a short phrase of two bars (5 to 7 notes, only 3 or 4 different pitches, mostly
    // steps, long notes and breaths), then the same phrase again as its answer. The verse sits low around the tonic;
    // the chorus hook comes down by steps from the fifth (5 4 3 2 3, as in so many rock choruses) and returns the
    // same every time. The notes are the style's own scale (minor, Phrygian, major), not a pentatonic run.

    // two bars of rhythm: 'x' a note, '-' it holds on, '.' a breath
    internal static readonly string[] VerseRhythms =
    [
        "....x-x-x---x-----x-x-x-------..", "x---x---x-x-x-----------........", "..x-x-x-x---x---x-------........",
        "x-x-x-----x-x-x---x-------......", "........x-x-x-x---x---x-------..", "x-----x-x-----x---x-x-x-------..",
    ];
    internal static readonly string[] HookRhythms =
    [
        "........x---x-x---x-x-----------", "x-----x-----x---x---------......", "....x-x---x---x---------........",
        "........x-x-x---x-------x-------", "x---x---x---x-------------------",
        // pop: syncopated, off the beat, a held note tied over
        "....x--.x-x-x---......x-x-x-----", "..x-x-x-x-x---x-------..........", "....x---x-x---x---x-------......",
    ];

    /// <summary>Hooks as steps of the scale above the tonic (0 the tonic, 4 the fifth): few notes, falling to rest.</summary>
    private static readonly int[][] Hooks =
    [
        [4, 3, 2, 1, 2], [4, 4, 3, 2, 2], [2, 3, 4, 4, 2], [5, 4, 4, 2, 2], [4, 2, 3, 1, 1], [4, 5, 4, 2, 2],
        // up in the octave, as a pop chorus jumps above its verse: up the chord to the tonic, or turning around it
        [2, 4, 7, 7, 4, 4, 4], [7, 8, 9, 8, 7, 7, 7], [7, 8, 8, 7, 7, 4, 4], [4, 7, 7, 8, 7, 7, 7],
    ];

    private static List<BackingHit> Melody(SongStyle style, IReadOnlyList<PlannedBar> bars, Random random)
    {
        var hits = new List<BackingHit>();
        var tonicPc = NoteNames.Mod12(style.TonicMidi);
        var formula = style.Mode.Formula();
        var home = 64 + NoteNames.Mod12(tonicPc - 4); // the tonic around E4, where a voice sits
        if (home > 68) home -= 12;
        // the scale's notes as steps from the tonic: step 0 the tonic, 7 its octave, -1 the note below
        int Pitch(int step) => home + 12 * (int)Math.Floor(step / (double)formula.Count) + formula[((step % formula.Count) + formula.Count) % formula.Count];

        // one motif per kind of section, the same each time the section comes back
        var verse = (Rhythm: Runs32(VerseRhythms[random.Next(VerseRhythms.Length)]), Steps: VerseSteps(random, centre: random.Next(0, 3)));
        var bridge = (Rhythm: Runs32(VerseRhythms[random.Next(VerseRhythms.Length)]), Steps: VerseSteps(random, centre: 3));
        var hook = (Rhythm: Runs32(HookRhythms[random.Next(HookRhythms.Length)]), Steps: Hooks[random.Next(Hooks.Length)]);

        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            // a phrase starts on every second bar of a section and needs both its bars
            if (bar.InSection % 2 != 0 || bar.InSection + 1 >= bar.SectionBars) continue;
            if (bar.Kind is SongSectionKind.Intro or SongSectionKind.Outro or SongSectionKind.Breakdown or SongSectionKind.Interlude || bars[i + 1].IsLast) continue;
            var (rhythm, steps) = bar.Kind switch
            {
                SongSectionKind.Chorus => hook,
                SongSectionKind.Bridge => bridge,
                _ => verse,
            };
            var phrase = bar.InSection / 2;
            var answer = phrase % 2 == 1;   // question, answer, question, answer
            var lift = phrase % 4 == 2 && bar.Kind != SongSectionKind.Chorus ? 1 : 0; // the third phrase a step higher: the line goes somewhere
            if (LiftsToChorus(bars, i) && bar.SectionBars >= 6) { lift = 2; answer = false; } // the verse's last phrase climbs and stays open
            if (bar.Kind == SongSectionKind.PreChorus)
            {
                // the verse's line, higher and higher, and it never comes home: the chorus does that
                lift = Math.Min(2 + phrase, 3);
                answer = false;
            }
            for (var k = 0; k < rhythm.Count; k++)
            {
                var (x, length) = rhythm[k];
                var step = steps[Math.Min(k, steps.Length - 1)] + lift;
                var lastNote = k == rhythm.Count - 1;
                // the question stops in the air (the second or the fifth), the answer comes home (the tonic or the third)
                // in the octave the line is in, so the end doesn't jump away from it
                var octave = (int)Math.Floor(step / (double)formula.Count) * formula.Count;
                var within = step - octave;
                if (lastNote) step = octave + (answer ? (within >= 2 ? 2 : 0) : (within >= 3 ? 4 : 1));
                var at = i + x / 16;
                var chord = bars[at].Chord.PitchClasses(tonicPc);
                var sung = Sung(i, x, length, Pitch(step), chord, length >= 4 || x % 8 == 0);
                // a phrase on one pitch only is a monotone, not a tune: its end then steps away
                if (lastNote && hits.Count >= k && hits.Skip(hits.Count - k).All(h => h.Midi == sung.Midi))
                    sung = sung with { Midi = Pitch(step - 1) == sung.Midi ? Pitch(step - 2) : Pitch(step - 1) };
                hits.Add(sung);
            }
        }
        return hits;
    }

    /// <summary>Shapes of a verse line around its centre (four neighbouring steps at most): rising and falling back, mostly by step.</summary>
    private static readonly int[][] VerseShapes =
    [
        [0, 1, 2, 2, 1, 0, 1, 0], [2, 1, 0, 1, 2, 1, 0, 0], [0, 0, 1, 2, 2, 1, 1, 0], [1, 2, 1, 0, -1, 0, 1, 0],
        [0, 1, 0, -1, 0, 1, 2, 1], [2, 2, 1, 0, 1, 0, -1, 0], [-1, 0, 1, 2, 1, 2, 1, 0],
        // the pop verse: almost spoken on one note, a neighbour now and then, a small leap at the end
        [1, 1, 0, 1, 1, 1, 0, 1], [1, 0, 1, 1, 1, 1, 0, 0], [0, 1, 1, 1, 0, -1, 2, 1],
    ];

    private static int[] VerseSteps(Random random, int centre) =>
        VerseShapes[random.Next(VerseShapes.Length)].Select(s => centre + s).ToArray();

    /// <summary>The notes of a two-bar rhythm: where each starts and how many sixteenths it lasts (a breath ends it).</summary>
    private static List<(int At, int Length)> Runs32(string rhythm)
    {
        var runs = new List<(int, int)>();
        for (var i = 0; i < rhythm.Length; i++)
        {
            if (rhythm[i] != 'x') continue;
            var j = i + 1;
            while (j < rhythm.Length && rhythm[j] == '-') j++;
            runs.Add((i, j - i));
        }
        return runs;
    }

    /// <summary>
    /// A sung note. A long or strong note that rubs against the chord by a half step moves onto the chord's note
    /// next to it; anything else keeps the line's own note, so the phrase stays recognisable over other chords.
    /// </summary>
    private static BackingHit Sung(int bar, int sixteenth, int length, int midi, IReadOnlyList<int> chordTones, bool exposed)
    {
        if (exposed && !chordTones.Contains(NoteNames.Mod12(midi)))
            foreach (var shift in new[] { -1, 1 }) // a whole step off (a ninth, a fourth) is a colour; a half step is a clash
                if (chordTones.Contains(NoteNames.Mod12(midi + shift))) { midi += shift; break; }
        return new BackingHit(bar + sixteenth * Sixteenth, length * Sixteenth * 0.92, midi, 0);
    }
}
