namespace Everpoint.Core.Model;

/// <summary>
/// How a guitarist would play a construction on the neck that is shown: a scale note after note upwards from its
/// lowest root, a chord strummed from the thickest string to the thinnest, an interval as two notes at once.
/// The result is a short <see cref="Phrase"/> with real strings and frets, so it sounds like that and the neck can
/// light up every note the moment it is played.
/// </summary>
public static class NeckRoute
{
    /// <param name="shown">The dots on the neck now (a shape, or the whole neck): the route stays on them where it can.</param>
    public static Phrase For(Fretboard board, MusicElement element, IReadOnlyList<FretPosition> shown) => element switch
    {
        Scale scale => Melody(board, shown, scale.Root, [.. scale.Formula, 12], Scale.NoteDurationMs),
        Interval interval => Strum(IntervalGrip(board, interval, shown), Chord.DurationMs),
        Chord chord => Strum(ChordShape(board, chord, shown), Chord.DurationMs),
        Voicing voicing => Strum(voicing.Notes, Chord.DurationMs),
        Note note => Melody(board, shown, note.Root, [0], Note.DurationMs, Note.ToMidi(note.Root, note.Octave)),
        _ => Phrase.Empty,
    };

    /// <summary>
    /// A chord, custom chord or interval as an arpeggio: its strings one after another in eighth notes at a tempo,
    /// from the thickest string to the thinnest — or back from the thinnest. Empty for anything else.
    /// </summary>
    public static Phrase Arpeggio(Fretboard board, MusicElement element, IReadOnlyList<FretPosition> shown, bool reversed, int bpm)
    {
        IReadOnlyList<VoicingNote> notes = element switch
        {
            Chord chord => ChordShape(board, chord, shown),
            Voicing voicing => voicing.Notes,
            Interval interval => IntervalGrip(board, interval, shown),
            _ => [],
        };
        if (notes.Count == 0) return Phrase.Empty;
        // an interval goes by pitch (its second note may be on a thicker string), a chord by strings
        int Key(VoicingNote n) => element is Interval ? n.Midi : n.StringIndex;
        var order = reversed ? notes.OrderByDescending(Key) : notes.OrderBy(Key);
        return new Phrase([.. order.Select(n => new PhraseStep(NoteDuration.Eighth, [n]))], Math.Clamp(bpm, 5, 600));
    }

    /// <summary>
    /// What ▶ plays in Theory with its switches: a scale note by note (or back down), an arpeggio, or a strum
    /// (reversed: from the thinnest string). Looped, a strum takes two beats of the tempo and a single note one.
    /// </summary>
    public static Phrase ForTheory(Fretboard board, MusicElement element, IReadOnlyList<FretPosition> shown,
        bool arpeggio, bool reversed, bool looped, int bpm)
    {
        if (arpeggio && element is (Chord or Voicing or Interval))
            return Arpeggio(board, element, shown, reversed, bpm);
        var route = For(board, element, shown);
        Phrase InTempo(IEnumerable<PhraseStep> steps, NoteDuration each) =>
            new([.. steps.Select(s => s with { Duration = each })], Math.Clamp(bpm, 5, 600));
        return element switch
        {
            Scale => InTempo(reversed ? route.Steps.Reverse() : route.Steps, NoteDuration.Eighth),
            Note => looped ? InTempo(route.Steps, NoteDuration.Quarter) : route,
            _ => Strums(),
        };

        Phrase Strums()
        {
            var steps = route.Steps.Select(s => s with { Upstroke = reversed }).ToList();
            return looped ? InTempo(steps, NoteDuration.Half) : new Phrase(steps, route.Tempo);
        }
    }

    /// <summary>
    /// The same as steps of a phrase being written, as the info panel plays it: a scale note by note, a chord or an
    /// interval as one strum (reversed: an upstroke), or with "arpeggio" one note in each step (reversed: from the top).
    /// </summary>
    public static IReadOnlyList<PhraseStep> StepsFor(Fretboard board, MusicElement element, IReadOnlyList<FretPosition> shown, NoteDuration duration,
        bool reversed = false, bool arpeggio = false)
    {
        IEnumerable<PhraseStep> steps = arpeggio && element is (Chord or Voicing or Interval)
            ? Arpeggio(board, element, shown, reversed, Phrase.DefaultTempo).Steps
            : For(board, element, shown).Steps;
        if (element is Scale && reversed) steps = steps.Reverse();
        else if (!arpeggio && reversed && element is not Note) steps = steps.Select(s => s with { Upstroke = true });
        return [.. steps.Select(s => s with { Duration = duration })];
    }

    /// <summary>A phrase whose quarter note lasts <paramref name="ms"/>.</summary>
    private static Phrase Steps(IEnumerable<PhraseStep> steps, int ms) =>
        new([.. steps], Math.Clamp((int)Math.Round(60000.0 / ms), 5, 600));

    /// <summary>Notes one after another, each a quarter: from the lowest root shown, then upwards by the offsets.</summary>
    private static Phrase Melody(Fretboard board, IReadOnlyList<FretPosition> shown, int root, IReadOnlyList<int> offsets, int ms,
        int? preferredMidi = null)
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
            if ((Nearest(board, candidates, midi, previous) ?? Nearest(board, AllPositions(board), midi, previous)) is not { } next) continue;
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

    /// <summary>
    /// An interval's two notes on two strings, so both can ring: from the lowest root shown that has the second note
    /// in reach (an open string is always in reach).
    /// </summary>
    private static IReadOnlyList<VoicingNote> IntervalGrip(Fretboard board, Interval interval, IReadOnlyList<FretPosition> shown)
    {
        const int reach = 5;
        (FretPosition Root, FretPosition Top)? fallback = null;
        var roots = shown.Where(p => p.PitchClass == interval.Root).ToList();
        if (roots.Count == 0) roots = [.. board.FindPositions(interval.Root)];
        foreach (var root in roots.OrderBy(p => (board.GetMidiAt(p.StringIndex, p.Fret), p.StringIndex)))
        {
            var midi = board.GetMidiAt(root.StringIndex, root.Fret) + interval.Semitones;
            bool Free(FretPosition p) => p.StringIndex != root.StringIndex;
            if ((Nearest(board, shown.Where(Free), midi, root) ?? Nearest(board, AllPositions(board).Where(Free), midi, root)) is not { } top) continue;
            fallback ??= (root, top);
            if (root.Fret == 0 || top.Fret == 0 || Math.Abs(root.Fret - top.Fret) <= reach) { fallback = (root, top); break; }
        }
        if (fallback is not { } grip) return [];
        return [.. new[] { grip.Root, grip.Top }.Select(p => new VoicingNote(p.StringIndex, p.Fret, board.GetMidiAt(p.StringIndex, p.Fret)))];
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
