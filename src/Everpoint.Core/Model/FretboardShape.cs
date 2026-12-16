using Everpoint.Core.Localization;
namespace Everpoint.Core.Model;

/// <summary>
/// A playable "shape": a small group of positions in one area of the neck, instead of every
/// occurrence of the notes everywhere. Each descendant has its own rule for what belongs to the shape.
/// </summary>
public abstract class FretboardShape
{
    /// <summary>Short label for a picker ("1", "6th string").</summary>
    public abstract string Label { get; }

    /// <summary>One-line explanation for a tooltip.</summary>
    public abstract string Hint { get; }

    /// <summary>Positions of the element that belong to this shape, labelled with degrees.</summary>
    public IReadOnlyList<FretPosition> Positions(Fretboard board, MusicElement element) =>
        Find(board, element)
            .Where(p => p.Fret >= 0 && p.Fret <= board.FretCount)
            .Select(p => p with { Degree = element.GetDegreeLabel(p.PitchClass) })
            .Distinct()
            .OrderBy(p => p.StringIndex).ThenBy(p => p.Fret)
            .ToList();

    protected abstract IEnumerable<FretPosition> Find(Fretboard board, MusicElement element);

    /// <summary>Lowest fret (0 = open) where a pitch class sounds on a string.</summary>
    protected static int LowestFret(Fretboard board, int stringIndex, int pitchClass) =>
        NoteNames.Mod12(pitchClass - board.Tuning.OpenStringsMidi[stringIndex]);

    protected static FretPosition At(Fretboard board, int stringIndex, int midi)
    {
        var fret = midi - board.Tuning.OpenStringsMidi[stringIndex];
        return new FretPosition(stringIndex, fret, NoteNames.Mod12(midi));
    }
}

/// <summary>
/// Scale pattern where every string gets the same number of consecutive scale notes, going up the scale
/// from a given degree on the lowest string. Three notes per string for 7-note scales gives the
/// classic seven 3NPS patterns; two notes per string for pentatonics gives the five pentatonic boxes.
/// </summary>
public sealed class NotesPerStringShape : FretboardShape
{
    public NotesPerStringShape(int startDegree, int notesPerString)
    {
        if (notesPerString < 1) throw new ArgumentOutOfRangeException(nameof(notesPerString));
        StartDegree = startDegree;
        NotesPerString = notesPerString;
    }

    /// <summary>0-based degree of the scale the pattern starts on (on the lowest string).</summary>
    public int StartDegree { get; }

    public int NotesPerString { get; }

    public override string Label => (StartDegree + 1).ToString();

    public override string Hint => Loc.Format(CoreText.Shape_PatternHint, StartDegree + 1, NotesPerString);

    protected override IEnumerable<FretPosition> Find(Fretboard board, MusicElement element)
    {
        if (element is not Scale scale) return [];
        var formula = scale.Formula;
        var n = formula.Count;
        var k = StartDegree % n;

        // Midi of the starting note: its lowest place on the lowest string.
        var startMidi = board.Tuning.OpenStringsMidi[0] + LowestFret(board, 0, scale.Root + formula[k]);
        var positions = Build(startMidi);
        // Near the nut a pattern can fall below fret 0 on the higher strings: play it an octave up instead.
        return positions.Any(p => p.Fret < 0) ? Build(startMidi + 12) : positions;

        List<FretPosition> Build(int start)
        {
            var rootMidi = start - formula[k];
            int Tone(int i) => rootMidi + formula[(k + i) % n] + 12 * ((k + i) / n);
            var result = new List<FretPosition>();
            for (var s = 0; s < board.StringCount; s++)
                for (var j = 0; j < NotesPerString; j++)
                    result.Add(At(board, s, Tone(s * NotesPerString + j)));
            return result;
        }
    }
}

/// <summary>
/// Blues box: a pentatonic box plus the "blue note" where it falls inside the box (or one fret above it)
/// on each string. Minor blues = minor pentatonic + ♭5; major blues = major pentatonic + ♭3.
/// </summary>
public sealed class BluesBoxShape(int box, ScaleType pentatonic = ScaleType.MinorPentatonic, int blueNote = 6) : FretboardShape
{
    private readonly NotesPerStringShape _pentatonic = new(box, 2);

    public override string Label => (box + 1).ToString();
    public override string Hint => Loc.Format(CoreText.Shape_BoxHint, box + 1, pentatonic.DisplayName(), Degrees.Label(blueNote));

    protected override IEnumerable<FretPosition> Find(Fretboard board, MusicElement element)
    {
        var boxNotes = _pentatonic.Positions(board, new Scale(element.Root, pentatonic));
        var blue = NoteNames.Mod12(element.Root + blueNote);
        var result = new List<FretPosition>(boxNotes);
        foreach (var onString in boxNotes.GroupBy(p => p.StringIndex))
        {
            // inside the box on that string, or one fret above it (the classic G-string bend note)
            var (low, high) = (onString.Min(p => p.Fret), onString.Max(p => p.Fret) + 1);
            for (var f = low; f <= Math.Min(high, board.FretCount); f++)
                if (board.GetNoteAt(onString.Key, f) == blue)
                    result.Add(new FretPosition(onString.Key, f, blue));
        }
        return result;
    }
}

/// <summary>
/// The element's notes inside a small window of frets around the root on a chosen string
/// (strings below the root string are left out, as when they are muted).
/// Used for chords. An interval is just its two notes as they are played, a note its one place on that string.
/// </summary>
public sealed class RootWindowShape : FretboardShape
{
    public RootWindowShape(int rootString, int fretsBelow = 1, int fretsAbove = 2)
    {
        RootString = rootString;
        FretsBelow = fretsBelow;
        FretsAbove = fretsAbove;
    }

    /// <summary>String index (0 = lowest) that carries the root.</summary>
    public int RootString { get; }
    public int FretsBelow { get; }
    public int FretsAbove { get; }

    /// <summary>Guitarists number strings from the thinnest: index 0 = "6th".</summary>
    public override string Label => Loc.StringLabel(6 - RootString);
    public override string Hint => Loc.Format(CoreText.Shape_RootHint, Loc.OnString(6 - RootString));

    protected override IEnumerable<FretPosition> Find(Fretboard board, MusicElement element)
    {
        if (element is Chord { Quality: ChordQuality.Power } && RootString + 2 < board.StringCount)
            return PowerChord(board, element.Root);
        if (element is Interval interval && FindGrip(board, interval) is var (rootFret, top))
            return [At(board, RootString, board.Tuning.OpenStringsMidi[RootString] + rootFret), top]; // just the two notes that ▶ plays
        if (element is Note)
            return [At(board, RootString, board.Tuning.OpenStringsMidi[RootString] + LowestFret(board, RootString, element.Root))];
        return Window(board, element, LowestFret(board, RootString, element.Root));
    }

    /// <summary>
    /// A power chord is the three-note grip: root, the fifth on the next string, the octave on the one after
    /// (shifted a fret up across the B string) — not every root and fifth within reach.
    /// </summary>
    private IEnumerable<FretPosition> PowerChord(Fretboard board, int root)
    {
        var rootMidi = board.Tuning.OpenStringsMidi[RootString] + LowestFret(board, RootString, root);
        return [At(board, RootString, rootMidi), At(board, RootString + 1, rootMidi + 7), At(board, RootString + 2, rootMidi + 12)];
    }

    /// <summary>
    /// Where an interval is played with the root on this string: the second note on another string in reach, so both
    /// can ring. Near the nut there may be none (E and F from the open 6th string): then it is taken an octave higher.
    /// </summary>
    private (int RootFret, FretPosition Top)? FindGrip(Fretboard board, Interval interval)
    {
        const int reach = 5;
        var lowest = LowestFret(board, RootString, interval.Root);
        foreach (var rootFret in new[] { lowest, lowest + 12 })
        {
            var midi = board.Tuning.OpenStringsMidi[RootString] + rootFret + interval.Semitones;
            var others = Enumerable.Range(0, board.StringCount).Where(s => s != RootString)
                .Select(s => At(board, s, midi)).Where(p => p.Fret >= 0 && p.Fret <= board.FretCount).ToList();
            var above = others.Where(p => p.StringIndex > RootString && Math.Abs(p.Fret - rootFret) <= reach).ToList();
            if (above.Count > 0) return (rootFret, above.MinBy(p => (Math.Abs(p.Fret - rootFret), p.StringIndex)));
            // an open root leaves the hand free to reach a thicker string
            var below = others.Where(p => rootFret == 0 && p.StringIndex < RootString && p.Fret <= 12).ToList();
            if (below.Count > 0) return (rootFret, below.MinBy(p => p.Fret));
        }
        return null;
    }

    private IEnumerable<FretPosition> Window(Fretboard board, MusicElement element, int rootFret)
    {
        var low = Math.Max(0, rootFret - FretsBelow);
        var high = rootFret + FretsAbove;
        var notes = element.GetPitchClasses();
        for (var s = RootString; s < board.StringCount; s++)
            for (var f = low; f <= Math.Min(high, board.FretCount); f++)
            {
                var pc = board.GetNoteAt(s, f);
                // On the root string itself the shape starts at the root.
                if (notes.Contains(pc) && (s != RootString || f >= rootFret))
                    yield return new FretPosition(s, f, pc);
            }
    }
}

/// <summary>Which shapes make sense for an element.</summary>
public static class ShapeCatalog
{
    public static IReadOnlyList<FretboardShape> For(MusicElement element) => element switch
    {
        Scale { Type: ScaleType.Blues } => Enumerable.Range(0, 5).Select(i => (FretboardShape)new BluesBoxShape(i)).ToList(),
        Scale { Type: ScaleType.MajorBlues } =>
            Enumerable.Range(0, 5).Select(i => (FretboardShape)new BluesBoxShape(i, ScaleType.MajorPentatonic, 3)).ToList(),
        Scale s when s.Formula.Count == 5 => Enumerable.Range(0, 5).Select(i => (FretboardShape)new NotesPerStringShape(i, 2)).ToList(),
        // 6, 7 and 8 notes: three notes per string, one pattern starting on each degree
        Scale s => Enumerable.Range(0, s.Formula.Count).Select(i => (FretboardShape)new NotesPerStringShape(i, 3)).ToList(),
        Note => [new RootWindowShape(0)], // one place: on the 6th string
        Voicing or Phrase => [],
        _ => Enumerable.Range(0, 4).Select(i => (FretboardShape)new RootWindowShape(i)).ToList(), // root on 6th…3rd string
    };

    /// <summary>Title for the picker: "3NPS", "Box" or "Root on".</summary>
    public static string Title(MusicElement element) => element switch
    {
        Scale { Type: ScaleType.Blues or ScaleType.MajorBlues } => CoreText.Shape_TitleBox,
        Scale s when s.Formula.Count == 5 => CoreText.Shape_TitleBox,
        Scale => CoreText.Shape_Title3Nps,
        _ => CoreText.Shape_TitleRoot,
    };
}
