using Everpoint.Core.Localization;
using Everpoint.Core.Import;
using Everpoint.Core.Model;

namespace Everpoint.Core.Songwriting;

/// <summary>A song put together: the tab, and the tuning and tone it is meant for.</summary>
/// <param name="Band">Drums, bass and a melody that play along (empty when the plan asks for none).</param>
public sealed record BuiltSong(Phrase Phrase, Tuning Tuning, string ToneId, IReadOnlyList<BackingTrack> Band);

/// <summary>One bar of the song as it was planned: what the band reads to play along with the guitar.</summary>
public sealed record PlannedBar(ChordStep Chord, SongSectionKind Kind, Texture Texture, int Section, int InSection, int SectionBars, bool IsLast)
{
    public bool IsFirstInSection => InSection == 0;
    public bool IsLastInSection => InSection == SectionBars - 1;
}

/// <summary>
/// Writes a song from a plan: each section takes its progression (verse or chorus chords of the mood), one bar per
/// chord, repeated to fill its bars, and plays it with its texture. The song always ends on the tonic, left ringing,
/// so it comes home. Riff patterns are picked by the seed: the same plan and seed give the same song.
/// </summary>
public static class SongBuilder
{
    internal const int LastFret = 15;

    public static BuiltSong Build(SongPlan plan)
    {
        var style = plan.KeyedStyle;
        var board = new Fretboard(style.Tuning, LastFret);
        var steps = new List<PhraseStep>();
        var bars = new List<PhraseBar>();
        var tonicPc = NoteNames.Mod12(style.TonicMidi);
        var minor = IsMinor(style);
        var planned = new List<PlannedBar>();

        for (var s = 0; s < plan.Sections.Count; s++)
        {
            var section = plan.Sections[s];
            var chords = ChordsFor(section.Kind, plan.Mood, style);
            var firstChorus = section.Kind == SongSectionKind.Chorus && plan.Sections.Take(s).All(p => p.Kind != SongSectionKind.Chorus);
            var random = new Random(Mix(plan.Seed, s, (int)section.Kind, (int)section.Texture));
            var player = new BarWriter(board, style, tonicPc, section.Texture, random);
            var count = Math.Clamp(section.Bars, 1, SectionPlan.MaxBars);
            // how fast the chords change: every bar, or (in a longer section, now and then) every two bars, room to breathe
            var barsPerChord = count >= 8 && chords.Count <= count / 2 && new Random(Mix(plan.Seed, s, 99)).NextDouble() < 0.35 ? 2 : 1;
            for (var b = 0; b < count; b++)
            {
                var last = s == plan.Sections.Count - 1 && b == count - 1;
                var chord = last ? ChordStep.Tonic(minor) : chords[b / barsPerChord % chords.Count];
                var texture = last ? Texture.Ring : section.Texture;
                // pop: the first chorus opens on held chords and the guitar comes in fully halfway, so the chorus grows too
                if (firstChorus && style.Genre == "Pop" && count >= 4 && b < count / 2) texture = Texture.Ring;
                steps.AddRange(player.Bar(chord, texture, fill: b == count - 1 && !last && count > 1, bar: b));
                bars.Add(new PhraseBar(4, 4, b == 0 ? SectionName(section.Kind) : null));
                planned.Add(new PlannedBar(chord, section.Kind, texture, s, b, count, last));
            }
        }

        var title = Loc.Format(Loc.Get("Create_Title"), style.Name, plan.Mood.Name);
        var band = plan.WithBand ? BandWriter.Write(style, planned, new Random(Mix(plan.Seed, 7, 77, 777))) : [];
        return new BuiltSong(new Phrase(steps, plan.Tempo, 4, bars, title), style.Tuning, style.ToneId, band);
    }

    /// <summary>
    /// The chords of a section: the verse and the breakdown take the verse's, the chorus its own, the bridge the
    /// chorus's from the other end, and the pre-chorus climbs (IV to V, or bVI to bVII) so the chorus lands.
    /// </summary>
    internal static IReadOnlyList<ChordStep> ChordsFor(SongSectionKind kind, SongMood mood, SongStyle style) => kind switch
    {
        SongSectionKind.Chorus => mood.ChorusChords,
        SongSectionKind.Bridge => mood.ChorusChords.Reverse().ToList(),
        SongSectionKind.PreChorus => ChordStep.ParseAll(IsMinor(style) ? "bVI bVI bVII bVII" : "IV IV V V"),
        _ => mood.VerseChords,
    };

    internal static bool IsMinor(SongStyle style) => style.Mode.Formula() is { Count: > 2 } f && f[2] == 3;

    /// <summary>A seed from several numbers, the same in every run (HashCode.Combine changes from run to run).</summary>
    internal static int Mix(params int[] parts)
    {
        unchecked
        {
            var h = 17;
            foreach (var p in parts) h = h * 31 + p;
            return h & int.MaxValue;
        }
    }

    public static string SectionName(SongSectionKind kind) => Loc.Get("Section_" + kind);
}

/// <summary>Writes one bar at a time for a section: its riff pattern is chosen once, so the section hangs together.</summary>
internal sealed class BarWriter
{
    private readonly Fretboard _board;
    private readonly SongStyle _style;
    private readonly int _tonicPc;
    private readonly Random _random;
    private readonly string _pattern;
    private readonly string _fill;

    // A bar of 16 sixteenths: a letter starts a note, '-' holds it a sixteenth longer.
    // P power chord, c palm-muted chug, 2…5 the scale's next notes above the root, b a half step above it.
    internal static readonly string[] Riffs =
    [
        "P-c-c-P-c-c-P-c-", "P-ccP-ccP-cc2-3-", "c-c-P---c-c-2-3-", "P---c-2-c-3-c-2-", "c-c-c-P-c-c-b-P-",
        "P-c-2-c-3-c-4-3-", "cccP-cccP-cccP-c", "P--cP--cP-c-2-3-", "c-cc2-ccc-cc3-cc", "P-------c-c-2-b-",
        "ccccP-ccccP-cc2-", "P-c-c-c-3-2-c-c-", "c-P-c-P-c-P-2-3-", "P---ccccP---cccc",
        "P-c-c-P-c-P-c-c-", "c-c-P-c-P-c-c-c-", "P-c-c-P-c-c-2-3-", // the stab on 1, the "and" of 2 and 3: 3+3+2
    ];
    internal static readonly string[] RiffFills =
        ["c-c-2-3-4-5-4-3-", "P-c-c-c-2-3-4-5-", "cccc2-3-cccc4-5-", "c-2-3-4-5-4-3-2-", "ccccccccP-P-P-P-", "c-c-c-c-P---P---"];
    internal static readonly string[] Gallops = ["P-ccc-ccc-ccc-cc", "c-ccP-ccc-ccP-cc", "P-ccc-ccP-ccc-cc", "Pcc-ccc-ccc-ccc-"];
    internal static readonly string[] GallopFills = ["P-ccc-ccc-cc2-3-", "P-ccc-cc2-3-4-5-", "P-ccc-ccc-ccP-P-"];
    internal static readonly string[] Pedals = ["P-c-c-c-P-c-c-c-", "P-c-c-P-c-c-P-c-", "P-cccP-cccP-cccc", "c-c-P-c-c-c-P-c-", "P---c-c-P---c-c-",
        "P-c-c-P-c-P-c-c-", "c-c-P-c-P-c-c-c-", "P-c-c-c-P-c-P-c-"];
    internal static readonly string[] Chorus =
        ["P-------P---P---", "P---P---P---P-P-", "P-----P-----P---", "P-P-P-P-P-P-P-P-", "P-----P-P-------", "P-------P-------",
         "P---------------", "P-----P-------P-", "P-------P-P-P-P-", "P-----P-----P-P-"];
    internal static readonly string[] Chugs = ["P-c-c-c-c-c-c-c-", "P-c-c-P-c-c-P-c-", "Pcccccccc-c-c-c-", "P-c-P-c-P-c-P-c-",
        "P-c-c-P-c-P-c-c-", "c-c-P-c-P-c-c-c-", "P-c-c-P-c-c-P-P-"];
    // D the whole chord down, U its top strings up; picking: a digit is a note of the chord from the bass (0) up.
    internal static readonly string[] Strums =
        ["D---D-U---U-D-U-", "D---D---D-U-D-U-", "D-D-U-D-U-D-U-D-", "D---D---D---D-U-", "D-----U---U-D-U-", "D---D-U-D---D-U-",
         "D-------D-U-D-U-", "D-----------D-U-"]; // a chord left to ring, then strummed again into the next bar
    internal static readonly string[] Pickings =
        ["0-2-3-4-5-4-3-2-", "0-3-2-4-0-3-2-4-", "0-2-4-3-1-2-4-3-", "0-3-4-5-3-4-1-4-", "0-2-3-2-4-2-3-2-", "0---2-3-4---3-2-", "0-4-3-4-2-4-3-4-",
         "0--2--3-0--2--3-", "0--3--4-5--4--3-", "0--2--4-3--2--1-"]; // 3+3+2: the ballad's arpeggio

    /// <summary>Every bank, for the check that each pattern fills a bar with note values a tab can write.</summary>
    internal static IEnumerable<string> AllPatterns => Riffs.Concat(RiffFills).Concat(Gallops).Concat(GallopFills).Concat(Pedals)
        .Concat(Chorus).Concat(Chugs).Concat(Strums).Concat(Pickings);

    private readonly string _answer;
    private readonly string _third;
    private readonly string _form;

    /// <summary>
    /// How the bars of a section follow each other, four at a time: A the section's pattern, B its answer, C a third
    /// one, a the first with a little change (an accent moved, another note). Repetition makes it stick, the change keeps
    /// it alive.
    /// </summary>
    internal static readonly string[] Forms = ["ABAB", "AAAB", "ABAC", "AABA", "AaAB", "ABaC", "AaBa"];

    public BarWriter(Fretboard board, SongStyle style, int tonicPc, Texture texture, Random random)
    {
        _board = board;
        _style = style;
        _tonicPc = tonicPc;
        _random = random;
        var (bank, fills) = texture switch
        {
            Texture.Riff => (Riffs, RiffFills),
            Texture.Gallop => (Gallops, GallopFills),
            Texture.Pedal => (Pedals, RiffFills),
            Texture.PowerChords => (Chorus, []),
            Texture.ChuggedChords => (Chugs, []),
            Texture.Strum => (Strums, []),
            Texture.Picking => (Pickings, []),
            _ => (["R---------------"], Array.Empty<string>()),
        };
        _pattern = Pick(bank);
        // the answer and a third: other patterns of the same bank, as many as it has
        _answer = bank.Length > 1 ? Pick(bank.Where(p => p != _pattern).ToArray()) : _pattern;
        _third = bank.Length > 2 ? Pick(bank.Where(p => p != _pattern && p != _answer).ToArray()) : _answer;
        _form = Pick(Forms);
        _varied = Vary(_pattern);
        _fill = fills.Length > 0 ? Pick(fills) : "";
    }

    private string Pick(string[] options) => options[_random.Next(options.Length)];

    private readonly string _varied;

    /// <summary>
    /// The pattern with one thing changed in its second half: a chug becomes a stab or a stab a chug, a strum turns
    /// round, a picked note goes to another string. The rhythm stays, so it is still heard as the same pattern.
    /// </summary>
    internal string Vary(string pattern)
    {
        var starts = Enumerable.Range(pattern.Length / 2, pattern.Length - pattern.Length / 2).Where(i => pattern[i] != '-').ToList();
        if (starts.Count == 0) return pattern;
        var at = starts[_random.Next(starts.Count)];
        var changed = pattern[at] switch
        {
            'c' => 'P',
            'P' => 'c',
            'D' => 'U',
            'U' => 'D',
            >= '1' and <= '5' and var d => (char)('1' + (d - '1' + 1 + _random.Next(3)) % 4),
            '0' => '2',
            var other => other,
        };
        return pattern[..at] + changed + pattern[(at + 1)..];
    }

    /// <summary>The pattern of a bar of the section, by the section's form.</summary>
    private string PatternFor(int bar) => _form[bar % _form.Length] switch
    {
        'B' => _answer,
        'C' => _third,
        'a' => _varied,
        _ => _pattern,
    };

    /// <summary>One bar of a chord. <paramref name="fill"/>: the section's last bar, which leads on into the next.</summary>
    public IEnumerable<PhraseStep> Bar(ChordStep chord, Texture texture, bool fill, int bar = 0)
    {
        var pattern = texture == Texture.Ring ? "R---------------" : fill && _fill.Length > 0 ? _fill : PatternFor(bar);
        var power = PowerChord(chord);
        var open = _style.OpenChords ? OpenChord(chord) : power;
        foreach (var (token, sixteenths) in Tokens(pattern))
        {
            var duration = new NoteDuration(sixteenths, 16);
            var notes = token switch
            {
                // a power chord sounds its own length and stops (let ring would smear them together under distortion);
                // only open chords ring on, string into string
                'R' => _style.OpenChords ? Styled(open, Ring) : Styled(FullPower(chord), Held),
                'P' when texture is Texture.PowerChords => Styled(FullPower(chord), Held),
                'P' when texture is Texture.ChuggedChords => Styled(power, Accent),
                'P' => Styled(power, Accent),
                'c' when texture is Texture.ChuggedChords => Styled(power, Muted),
                'c' when texture is Texture.Pedal => Styled([Pedal()], Muted),
                'c' => Styled([power[0]], Muted),
                'b' => [Above(power[0], 1)],
                >= '2' and <= '5' when texture is Texture.Riff or Texture.Gallop or Texture.Pedal => [ScaleNote(power[0], token - '1')],
                'D' => Styled(open, Ring),
                'U' => Styled(open.Skip(Math.Max(0, open.Count - 4)).ToList(), Ring),
                >= '0' and <= '5' => Styled([open[Math.Min(token - '0', open.Count - 1)]], Ring),
                _ => [],
            };
            yield return new PhraseStep(duration, notes).WithNotes(notes);
        }
    }

    private static readonly NoteStyle Ring = new(LetRing: true);
    private static readonly NoteStyle Accent = new(Accent: 1);
    private static readonly NoteStyle Held = new();
    private static readonly NoteStyle Muted = new(PalmMute: true);

    private static IReadOnlyList<VoicingNote> Styled(IReadOnlyList<VoicingNote> notes, NoteStyle style) =>
        notes.Select(n => n with { Style = style }).ToList();

    private static IEnumerable<(char Token, int Sixteenths)> Tokens(string pattern)
    {
        for (var i = 0; i < pattern.Length;)
        {
            var j = i + 1;
            while (j < pattern.Length && pattern[j] == '-') j++;
            yield return (pattern[i], j - i);
            i = j;
        }
    }

    // ---- Where the notes are ----

    private VoicingNote Note(int stringIndex, int fret) => new(stringIndex, fret, _board.GetMidiAt(stringIndex, fret));

    private int FretFor(int stringIndex, int pc) => NoteNames.Mod12(pc - _board.Tuning.OpenStringsMidi[stringIndex]);

    /// <summary>The key's tonic on the lowest string: the pedal a metal verse chugs on.</summary>
    private VoicingNote Pedal() => Note(0, FretFor(0, _tonicPc));

    /// <summary>Root and fifth, low on the neck: on the lowest string up to fret 7, else on the next one.</summary>
    private IReadOnlyList<VoicingNote> PowerChord(ChordStep chord)
    {
        var rootPc = chord.PitchClasses(_tonicPc)[0];
        var stringIndex = FretFor(0, rootPc) <= 7 ? 0 : 1;
        var root = Note(stringIndex, FretFor(stringIndex, rootPc));
        return [root, At(stringIndex + 1, root.Midi + 7)];
    }

    /// <summary>The power chord with the octave on top: fuller, for chords that ring.</summary>
    private IReadOnlyList<VoicingNote> FullPower(ChordStep chord)
    {
        var two = PowerChord(chord);
        return [.. two, At(two[1].StringIndex + 1, two[0].Midi + 12)];
    }

    /// <summary>A pitch on a string (the fret it needs there).</summary>
    private VoicingNote At(int stringIndex, int midi) => Note(stringIndex, midi - _board.Tuning.OpenStringsMidi[stringIndex]);

    private VoicingNote Above(VoicingNote root, int semitones) => Near(root, root.Midi + semitones);

    /// <summary>The scale's n-th note above the root (1 = the next one), on the root's string or the one above.</summary>
    private VoicingNote ScaleNote(VoicingNote root, int steps)
    {
        var scale = _style.Mode.Formula().Select(s => NoteNames.Mod12(_tonicPc + s)).ToHashSet();
        var midi = root.Midi;
        for (var n = 0; n < steps;) if (scale.Contains(NoteNames.Mod12(++midi))) n++;
        return Near(root, midi);
    }

    /// <summary>A pitch within the hand's reach of a note: on its string, or the next string up when it is too far.</summary>
    private VoicingNote Near(VoicingNote from, int midi)
    {
        var fret = midi - _board.Tuning.OpenStringsMidi[from.StringIndex];
        var next = from.StringIndex + 1;
        var tooFar = fret - from.Fret > 4 && next < _board.StringCount && midi >= _board.Tuning.OpenStringsMidi[next];
        return tooFar ? At(next, midi) : Note(from.StringIndex, fret);
    }

    /// <summary>
    /// An open-position chord shape with the root in the bass: the lowest place on the neck where four frets (and the
    /// open strings, at the nut) hold every tone of the chord, sounding as many strings as can be.
    /// </summary>
    internal IReadOnlyList<VoicingNote> OpenChord(ChordStep chord)
    {
        var tones = chord.PitchClasses(_tonicPc);
        var open = _board.Tuning.OpenStringsMidi;
        for (var window = 0; window <= 7; window++)
        {
            List<VoicingNote>? best = null;
            for (var bass = 0; bass <= 2; bass++)
            {
                var bassFret = FretFor(bass, tones[0]);
                if (!InReach(bassFret, window)) bassFret += 12;
                if (!InReach(bassFret, window) || bassFret > SongBuilder.LastFret) continue;
                var shape = new List<VoicingNote> { Note(bass, bassFret) };
                for (var s = bass + 1; s < open.Count; s++)
                {
                    // every string above the bass: the lowest fret in reach that sounds a chord tone
                    var fret = Enumerable.Range(0, SongBuilder.LastFret + 1).Where(f => InReach(f, window) && tones.Contains(NoteNames.Mod12(open[s] + f)))
                        .Cast<int?>().FirstOrDefault();
                    if (fret is null) break;
                    shape.Add(Note(s, fret.Value));
                }
                if (!tones.All(t => shape.Any(n => n.PitchClass == t)) || shape.Count < 4) continue;
                if (best is null || shape.Count > best.Count) best = shape;
            }
            if (best is not null) return best;
        }
        return FullPower(chord); // no open shape anywhere: the power chord still says it
    }

    private static bool InReach(int fret, int window) => fret == 0 && window <= 1 || fret >= Math.Max(window, 1) && fret <= window + 3;
}
