using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>One step of a melody: notes that start together (none = a rest) and how long they last.</summary>
public sealed record PhraseStep(NoteDuration Duration, IReadOnlyList<VoicingNote> Notes)
{
    [JsonIgnore]
    public bool IsRest => Notes.Count == 0;

    public static PhraseStep Rest(NoteDuration duration) => new(duration, []);

    /// <summary>Puts a note on a string (replacing the one there) or takes it off — like a voicing.</summary>
    public PhraseStep Toggle(Fretboard board, int stringIndex, int fret)
    {
        var existing = Notes.FirstOrDefault(n => n.StringIndex == stringIndex);
        var rest = Notes.Where(n => n.StringIndex != stringIndex).ToList();
        if (existing is null || existing.Fret != fret)
            rest.Add(new VoicingNote(stringIndex, fret, board.GetMidiAt(stringIndex, fret)));
        return this with { Notes = rest.OrderBy(n => n.StringIndex).ToList() };
    }
}

/// <summary>
/// A melody or riff: steps in time, each a note, a chord or a rest with a duration, played at a tempo.
/// Time signature is 4/4.
/// </summary>
public class Phrase : MusicElement
{
    public const int DefaultTempo = 100;
    public static readonly NoteDuration Bar = NoteDuration.Whole; // 4/4

    private readonly List<PhraseStep> _steps;

    [JsonConstructor]
    public Phrase(IReadOnlyList<PhraseStep> steps, int tempo = DefaultTempo) : base(FirstPitchClass(steps))
    {
        _steps = steps.ToList();
        Tempo = tempo;
        Validate();
    }

    public static Phrase Empty { get; } = new([]);

    public IReadOnlyList<PhraseStep> Steps => _steps;

    /// <summary>Beats (quarter notes) per minute.</summary>
    public int Tempo { get; }

    [JsonIgnore]
    public bool IsEmpty => _steps.Count == 0;

    /// <summary>Total length in whole notes (= bars in 4/4).</summary>
    [JsonIgnore]
    public double Length => _steps.Sum(s => s.Duration.Value);

    [JsonIgnore]
    public int BarCount => (int)Math.Ceiling(Length - 1e-9);

    /// <summary>When each step starts, in whole notes from the beginning.</summary>
    public IReadOnlyList<double> StepStarts()
    {
        var starts = new List<double>();
        var t = 0.0;
        foreach (var s in _steps) { starts.Add(t); t += s.Duration.Value; }
        return starts;
    }

    [JsonIgnore]
    public override string Name => IsEmpty ? "Empty phrase" : $"Phrase · {BarCount} bar{(BarCount == 1 ? "" : "s")}";

    public override IReadOnlyList<int> GetPitchClasses() =>
        _steps.SelectMany(s => s.Notes).OrderBy(n => n.Midi).Select(n => n.PitchClass).Distinct().ToList();

    /// <summary>Every place the phrase touches.</summary>
    public override IReadOnlyList<FretPosition> GetPositions(Fretboard board) =>
        _steps.SelectMany(s => s.Notes)
            .Select(n => new FretPosition(n.StringIndex, n.Fret, n.PitchClass, GetDegreeLabel(n.PitchClass)))
            .Distinct()
            .ToList();

    /// <summary>Plays step after step in time: single notes, chords (strummed) and rests.</summary>
    public override void Play(IAudioPlayer player)
    {
        foreach (var step in _steps)
        {
            var ms = step.Duration.ToMilliseconds(Tempo);
            switch (step.Notes.Count)
            {
                case 0: player.Rest(ms); break;
                case 1: player.PlayTone(Note.FrequencyOfMidi(step.Notes[0].Midi), ms); break;
                default: player.PlayTogether(step.Notes.OrderBy(n => n.StringIndex).Select(n => Note.FrequencyOfMidi(n.Midi)), ms); break;
            }
        }
    }

    public override string Describe() =>
        IsEmpty
            ? "Pick a duration, click the neck to put notes in the step, then add the next step."
            : $"{_steps.Count} steps, {BarCount} bar{(BarCount == 1 ? "" : "s")} of 4/4 at {Tempo} BPM: " +
              string.Join("  ·  ", _steps.Select(s => (s.IsRest ? "rest" : string.Join("+", s.Notes.Select(n => NoteNames.ToName(n.PitchClass)))) + " " + s.Duration));

    public override void Validate()
    {
        base.Validate();
        if (Tempo is < 20 or > 300)
            throw new ArgumentOutOfRangeException(nameof(Tempo), Tempo, "Tempo must be 20–300 BPM");
        if (_steps.Any(s => s.Notes.GroupBy(n => n.StringIndex).Any(g => g.Count() > 1)))
            throw new EverpointException("A step can have only one note per string");
    }

    // ---- Editing: a phrase is immutable, every edit returns a new one ----

    public Phrase WithTempo(int tempo) => new(_steps, tempo);

    public Phrase Insert(int index, PhraseStep step)
    {
        var steps = _steps.ToList();
        steps.Insert(Math.Clamp(index, 0, steps.Count), step);
        return new Phrase(steps, Tempo);
    }

    public Phrase Replace(int index, PhraseStep step)
    {
        var steps = _steps.ToList();
        steps[index] = step;
        return new Phrase(steps, Tempo);
    }

    public Phrase RemoveAt(int index)
    {
        var steps = _steps.ToList();
        steps.RemoveAt(index);
        return new Phrase(steps, Tempo);
    }

    /// <summary>Moves the whole phrase up or down by the nearest way (frets shift with it).</summary>
    protected override MusicElement WithRoot(int newRoot)
    {
        var notes = _steps.SelectMany(s => s.Notes).ToList();
        if (notes.Count == 0) return this;
        var shift = NoteNames.Mod12(newRoot - Root);
        if (shift > 6) shift -= 12;
        if (notes.Min(n => n.Fret) + shift < 0) shift += 12;
        return new Phrase(_steps.Select(s => s with
        {
            Notes = s.Notes.Select(n => n with { Fret = n.Fret + shift, Midi = n.Midi + shift }).ToList(),
        }).ToList(), Tempo);
    }

    private static int FirstPitchClass(IReadOnlyList<PhraseStep> steps) =>
        steps.SelectMany(s => s.Notes).Select(n => n.PitchClass).DefaultIfEmpty(0).First();
}
