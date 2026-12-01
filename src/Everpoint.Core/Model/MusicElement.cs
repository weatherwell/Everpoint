using Everpoint.Core.Localization;
using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>
/// Abstract base for every musical element: note, interval, chord, scale.
/// All of them answer the same question, "which notes do I have?",
/// but each one computes the answer in its own way.
/// </summary>
// Polymorphic JSON: a "$type" field tells the reader which descendant to create.
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(Note), "note")]
[JsonDerivedType(typeof(Interval), "interval")]
[JsonDerivedType(typeof(Chord), "chord")]
[JsonDerivedType(typeof(Scale), "scale")]
[JsonDerivedType(typeof(Voicing), "voicing")]
[JsonDerivedType(typeof(Phrase), "phrase")]
public abstract class MusicElement : IPlayable, IFretboardRenderable
{
    /// <summary>Octave used for playback (A4 = 440 Hz).</summary>
    protected const int PlaybackOctave = 4;

    protected MusicElement(int root)
    {
        if (root is < 0 or > 11)
            throw new InvalidNoteException(Loc.Format(CoreText.Error_PitchClassOutside, root));
        Root = root;
    }

    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Root note as a pitch class (0 = C … 11 = B).</summary>
    public int Root { get; }

    // ---- Abstract members: every descendant must implement them ----

    [JsonIgnore]
    public abstract string Name { get; }

    public abstract IReadOnlyList<int> GetPitchClasses();

    public abstract void Play(IAudioPlayer player);

    /// <summary>Creates the same construction on another root (used by Transpose).</summary>
    protected abstract MusicElement WithRoot(int newRoot);

    // ---- Virtual members: default behaviour, may be overridden ----

    public virtual string Describe() =>
        $"{Name}: {string.Join(", ", GetPitchClasses().Select(NoteNames.ToName))}";

    /// <summary>Checks that the element is consistent; throws an <see cref="EverpointException"/> if not.</summary>
    public virtual void Validate() { }

    public virtual string GetDegreeLabel(int pitchClass) => Degrees.Label(pitchClass - Root);

    // ---- Overloaded methods ----

    public MusicElement Transpose(int semitones) => WithRoot(NoteNames.Mod12(Root + semitones));

    public MusicElement Transpose(Note newRoot) => WithRoot(newRoot.Root);

    // ---- IFretboardRenderable: by default every place where the notes sound; Voicing overrides it ----

    public virtual IReadOnlyList<FretPosition> GetPositions(Fretboard board) =>
        GetPitchClasses()
            .SelectMany(board.FindPositions)
            .Select(p => p with { Degree = GetDegreeLabel(p.PitchClass) })
            .OrderBy(p => p.StringIndex).ThenBy(p => p.Fret)
            .ToList();

    public override string ToString() => Name;

    // ---- Helpers for descendants ----

    /// <summary>Frequencies of the given offsets (in semitones) above the root, starting in octave 4.</summary>
    protected IEnumerable<double> FrequenciesFromRoot(IEnumerable<int> semitoneOffsets) =>
        semitoneOffsets.Select(o => Note.FrequencyOfMidi(Note.ToMidi(Root, PlaybackOctave) + o));
}
