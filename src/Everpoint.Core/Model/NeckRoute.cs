namespace Everpoint.Core.Model;

/// <summary>
/// How a guitarist would play a construction on the neck that is shown: a scale note after note upwards from its
/// lowest root, a chord strummed from the thickest string to the thinnest, an interval as two notes and then together.
/// The result is a short <see cref="Phrase"/> with real strings and frets, so it sounds like that and the neck can
/// light up every note the moment it is played.
/// </summary>
public static class NeckRoute
{
    /// <param name="shown">The dots on the neck now (a shape, or the whole neck): the route stays on them where it can.</param>
    public static Phrase For(Fretboard board, MusicElement element, IReadOnlyList<FretPosition> shown) => element switch
    {
        Scale scale => Melody(board, shown, scale.Root, [.. scale.Formula, 12], Scale.NoteDurationMs),
        Interval interval => WithTogether(Melody(board, shown, interval.Root, [0, interval.Semitones], Interval.NoteDurationMs, otherString: true)),
        Chord chord => Strum(ChordShape(board, chord, shown), Chord.DurationMs),
        Voicing voicing => Strum(voicing.Notes, Chord.DurationMs),
        Note note => Melody(board, shown, note.Root, [0], Note.DurationMs, Note.ToMidi(note.Root, note.Octave)),
        _ => Phrase.Empty,
    };

    /// <summary>
    /// A chord (or custom chord) as an arpeggio: its strings one after another in eighth notes at a tempo,
    /// from the thickest string to the thinnest — or back from the thinnest. Empty for anything else.
    /// </summary>
    public static Phrase Arpeggio(Fretboard board, MusicElement element, IReadOnlyList<FretPosition> shown, bool reversed, int bpm)
    {
        IReadOnlyList<VoicingNote> notes = element switch
        {
            Chord chord => ChordShape(board, chord, shown),
            Voicing voicing => voicing.Notes,
            _ => [],
        };
        if (notes.Count == 0) return Phrase.Empty;
        var order = reversed ? notes.OrderByDescending(n => n.StringIndex) : notes.OrderBy(n => n.StringIndex);
        return new Phrase([.. order.Select(n => new PhraseStep(NoteDuration.Eighth, [n]))], Math.Clamp(bpm, 5, 600));
    }

    /// <summary>
    /// The same as steps of a phrase being written: a scale note by note as it is played, anything else (an interval
    /// too) as one step with all its notes.
    /// </summary>
    public static IReadOnlyList<PhraseStep> StepsFor(Fretboard board, MusicElement element, IReadOnlyList<FretPosition> shown, NoteDuration duration)
    {
        var steps = For(board, element, shown).Steps;
        return [.. (element is Scale ? steps : steps.TakeLast(1)).Select(s => s with { Duration = duration })];
    }

    /// <summary>A phrase whose quarter note lasts <paramref name="ms"/>.</summary>
    private static Phrase Steps(IEnumerable<PhraseStep> steps, int ms) =>
        new([.. steps], Math.Clamp((int)Math.Round(60000.0 / ms), 5, 600));

    /// <summary>Notes one after another, each a quarter: from the lowest root shown, then upwards by the offsets.</summary>
    /// <param name="otherString">Every note on its own string (an interval is then played together: both must ring).</param>
    private static Phrase Melody(Fretboard board, IReadOnlyList<FretPosition> shown, int root, IReadOnlyList<int> offsets, int ms,
        int? preferredMidi = null, bool otherString = false)
    {
        var candidates = shown.Count > 0 ? shown : [.. board.FindPositions(root)];
        var roots = candidates.Where(p => p.PitchClass == NoteNames.Mod12(root)).ToList();
        if (roots.Count == 0) return Phrase.Empty;
        var exact = roots.Where(p => board.GetMidiAt(p.StringIndex, p.Fret) == preferredMidi).ToList();
        var start = exact.Count > 0 ? exact[0] : roots.MinBy(p => (board.GetMidiAt(p.StringIndex, p.Fret), p.StringIndex));
        var rootMidi = board.GetMidiAt(start.StringIndex, start.Fret);

        var steps = new List<PhraseStep>();
        var previous = start;
        foreach (var offset in offsets)
        {
            var midi = rootMidi + offset;
            var used = otherString ? steps.SelectMany(st => st.Notes).Select(n => n.StringIndex).ToHashSet() : [];
            bool Free(FretPosition p) => !used.Contains(p.StringIndex);
            if ((Nearest(board, candidates.Where(Free), midi, previous) ?? Nearest(board, AllPositions(board).Where(Free), midi, previous)) is not { } next) continue;
            steps.Add(new PhraseStep(NoteDuration.Quarter, [new VoicingNote(next.StringIndex, next.Fret, midi)]));
            previous = next;
        }
        return Steps(steps, ms);
    }

    /// <summary>The position of a pitch closest to where the hand is: few frets away, preferably the same or the next string.</summary>
    private static FretPosition? Nearest(Fretboard board, IEnumerable<FretPosition> positions, int midi, FretPosition from)
    {
        var matching = positions.Where(p => board.GetMidiAt(p.StringIndex, p.Fret) == midi).ToList();
        return matching.Count == 0
            ? null
            : matching.MinBy(p => Math.Abs(p.Fret - from.Fret) + 2 * Math.Abs(p.StringIndex - from.StringIndex) + (p.StringIndex < from.StringIndex ? 3 : 0));
    }

    private static IEnumerable<FretPosition> AllPositions(Fretboard board) =>
        Enumerable.Range(0, 12).SelectMany(board.FindPositions);

    /// <summary>Two notes one after the other, then both together (twice as long).</summary>
    private static Phrase WithTogether(Phrase melody)
    {
        if (melody.Steps.Count < 2) return melody;
        var both = melody.Steps.SelectMany(s => s.Notes).GroupBy(n => n.StringIndex).Select(g => g.Last()).ToList();
        return new Phrase([.. melody.Steps, new PhraseStep(NoteDuration.Half, both)], melody.Tempo);
    }

    /// <summary>
    /// The chord as it is shown when it is one playable shape (one note per string); otherwise the shape around
    /// its lowest root (6th string first), picked like "Edit as voicing".
    /// </summary>
    private static IReadOnlyList<VoicingNote> ChordShape(Fretboard board, Chord chord, IReadOnlyList<FretPosition> shown)
    {
        if (shown.Count > 0 && shown.GroupBy(p => p.StringIndex).All(g => g.Count() == 1))
            return [.. shown.Select(p => new VoicingNote(p.StringIndex, p.Fret, board.GetMidiAt(p.StringIndex, p.Fret)))];
        for (var rootString = 0; rootString < 4; rootString++)
        {
            var voicing = Voicing.FromShape(board, chord, new RootWindowShape(rootString));
            if (!voicing.IsEmpty) return voicing.Notes;
        }
        return [];
    }

    /// <summary>All the notes in one step: the renderer strums them from the thickest string to the thinnest.</summary>
    private static Phrase Strum(IReadOnlyList<VoicingNote> notes, int ms) =>
        notes.Count == 0 ? Phrase.Empty : Steps([new PhraseStep(NoteDuration.Quarter, [.. notes.OrderBy(n => n.StringIndex)])], ms);
}
