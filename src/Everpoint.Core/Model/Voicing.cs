using Everpoint.Core.Localization;
using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>One fretted note of a voicing: a string, a fret and the exact pitch (MIDI).</summary>
/// <param name="Style">How it is played (muted, slid into…), apart from the notes it sounds with.</param>
/// <param name="Technique">Its own bend and/or vibrato: in a unison bend one string moves and the other stays.</param>
public sealed record VoicingNote(int StringIndex, int Fret, int Midi, NoteStyle? Style = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Articulation? Technique = null)
{
    [JsonIgnore]
    public int PitchClass => NoteNames.Mod12(Midi);
}

/// <summary>
/// A free construction: exact places on the neck, at most one note per string (like a chord shape
/// you actually play). Unlike the other elements it knows *where* its notes are, not only *which* notes.
/// Its root is the lowest note; the name is recognised automatically ("Am7", "C/E") when it is a known chord.
/// </summary>
public class Voicing : MusicElement
{
    public const int StrumMs = 1400;

    private readonly List<VoicingNote> _notes;

    [JsonConstructor]
    public Voicing(IReadOnlyList<VoicingNote> notes) : base(notes.Count == 0 ? 0 : notes.MinBy(n => n.Midi)!.PitchClass)
    {
        _notes = notes.OrderBy(n => n.StringIndex).ToList();
        Validate();
    }

    public static Voicing Empty { get; } = new([]);

    /// <summary>Notes from the lowest string up.</summary>
    public IReadOnlyList<VoicingNote> Notes => _notes;

    [JsonIgnore]
    public bool IsEmpty => _notes.Count == 0;

    /// <summary>The chord this voicing spells, if it is one (bass note first, so "C/E" for an inversion).</summary>
    [JsonIgnore]
    public Chord? RecognisedChord => IsEmpty ? null : ChordRecognizer.Identify(GetPitchClasses(), Root);

    /// <summary>What its degrees are counted from: the root of the recognised chord (C for "C/E"), otherwise the bass.</summary>
    [JsonIgnore]
    public int Tonic => RecognisedChord?.Root ?? Root;

    [JsonIgnore]
    public override string Name
    {
        get
        {
            if (IsEmpty) return CoreText.Voicing_Empty;
            if (RecognisedChord is { } chord)
                return chord.Root == Root ? chord.Name : $"{chord.Name}/{NoteNames.ToName(Root)}";
            return string.Join(" ", _notes.OrderBy(n => n.Midi).Select(n => NoteNames.ToName(n.PitchClass)).Distinct());
        }
    }

    public override IReadOnlyList<int> GetPitchClasses() =>
        _notes.OrderBy(n => n.Midi).Select(n => n.PitchClass).Distinct().ToList();

    /// <summary>Degrees are counted from the chord's root when it is recognised, otherwise from the bass.</summary>
    public override string GetDegreeLabel(int pitchClass)
    {
        if (RecognisedChord is { } chord) return chord.GetDegreeLabel(pitchClass);
        return base.GetDegreeLabel(pitchClass);
    }

    /// <summary>Exactly the fretted places — not every occurrence on the neck.</summary>
    public override IReadOnlyList<FretPosition> GetPositions(Fretboard board) =>
        _notes.Select(n => new FretPosition(n.StringIndex, n.Fret, n.PitchClass, GetDegreeLabel(n.PitchClass))).ToList();

    /// <summary>Strummed from the lowest string, with the exact pitches.</summary>
    public override void Play(IAudioPlayer player)
    {
        if (IsEmpty) return;
        player.PlayTogether(_notes.OrderBy(n => n.StringIndex).Select(n => Note.FrequencyOfMidi(n.Midi)), StrumMs);
    }

    public override string Describe()
    {
        if (IsEmpty) return CoreText.Voicing_HintEmpty;
        var frets = string.Join("-", Enumerable.Range(0, 6).Select(s => _notes.FirstOrDefault(n => n.StringIndex == s) is { } n ? n.Fret.ToString() : "x"));
        return RecognisedChord is { } chord
            ? $"{Loc.Format(CoreText.Voicing_Chord, Name, frets, string.Join(", ", GetPitchClasses().Select(NoteNames.ToName)))}. {chord.Quality.Mood()}"
            : Loc.Format(CoreText.Voicing_Plain, frets, string.Join(", ", GetPitchClasses().Select(NoteNames.ToName)));
    }

    public override void Validate()
    {
        base.Validate();
        if (_notes.GroupBy(n => n.StringIndex).Any(g => g.Count() > 1))
            throw new EverpointException(CoreText.Error_VoicingOneNotePerString);
        if (_notes.Any(n => n.Fret < 0))
            throw new FretOutOfRangeException(CoreText.Error_NegativeFret);
    }

    /// <summary>Puts a note on a string (replacing the one already there), or removes it if it is the same place.</summary>
    public Voicing Toggle(Fretboard board, int stringIndex, int fret)
    {
        var existing = _notes.FirstOrDefault(n => n.StringIndex == stringIndex);
        var rest = _notes.Where(n => n.StringIndex != stringIndex).ToList();
        if (existing is null || existing.Fret != fret)
            rest.Add(new VoicingNote(stringIndex, fret, board.GetMidiAt(stringIndex, fret)));
        return new Voicing(rest);
    }

    /// <summary>Moves the whole shape along the neck (the nearest way), like sliding a barre chord.</summary>
    protected override MusicElement WithRoot(int newRoot)
    {
        if (IsEmpty) return this;
        var shift = NoteNames.Mod12(newRoot - Root);
        if (shift > 6) shift -= 12;
        if (_notes.Min(n => n.Fret) + shift < 0) shift += 12;
        return Moved(_ => shift);
    }

    /// <summary>
    /// The same construction from another tonic, every degree kept, as close to this one on the neck as it goes: the
    /// shape slides the shorter way, or the other way when that would leave the neck.
    /// </summary>
    /// <param name="lastFret">The last fret in sight: the shape stays within it when it can.</param>
    public Voicing MovedTo(int tonic, Fretboard board, int lastFret)
    {
        if (IsEmpty) return this;
        var up = NoteNames.Mod12(tonic - Tonic);
        if (up == 0) return this;
        var (low, high) = (_notes.Min(n => n.Fret), _notes.Max(n => n.Fret));
        int[] shifts = [.. new[] { up, up - 12 }.OrderBy(Math.Abs)];
        foreach (var last in new[] { Math.Min(lastFret, board.FretCount), board.FretCount })
            foreach (var shift in shifts)
                if (low + shift >= 0 && high + shift <= last) return Moved(_ => shift);
        // spread over the whole neck: the notes that would fall off its end sound an octave lower
        return Moved(n => n.Fret + up <= board.FretCount ? up : up - 12);
    }

    private Voicing Moved(Func<VoicingNote, int> shift) =>
        new(_notes.Select(n => n with { Fret = n.Fret + shift(n), Midi = n.Midi + shift(n) }).ToList());

    /// <summary>
    /// Turns a chord into something you can actually play: inside a shape (e.g. the four-fret window
    /// around the root) it picks at most one note per string, preferring notes the chord still misses
    /// (root, fifth, third, seventh, then the rest), so you get the familiar barre/CAGED shapes.
    /// </summary>
    public static Voicing FromShape(Fretboard board, Chord chord, FretboardShape shape)
    {
        var positions = shape.Positions(board, chord);
        var covered = new HashSet<int>();
        var notes = new List<VoicingNote>();
        int Priority(int pc) => Degrees.Role(pc - chord.Root) switch
        {
            DegreeRole.Root => 0, DegreeRole.Fifth => 1, DegreeRole.Third => 2, DegreeRole.Seventh => 3, _ => 4,
        };

        foreach (var onString in positions.GroupBy(p => p.StringIndex).OrderBy(g => g.Key))
        {
            var pick = onString
                .OrderBy(p => covered.Contains(p.PitchClass) ? 1 : 0) // something new first
                .ThenBy(p => Priority(p.PitchClass))
                .ThenBy(p => p.Fret)
                .First();
            covered.Add(pick.PitchClass);
            notes.Add(new VoicingNote(pick.StringIndex, pick.Fret, board.GetMidiAt(pick.StringIndex, pick.Fret)));
        }
        return new Voicing(notes);
    }
}
