using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>
/// One step of a melody: notes that start together (none = a rest) and how long they last.
/// A <see cref="Tied"/> step continues the previous step's notes without striking them again.
/// <see cref="Technique"/> adds a bend and/or vibrato.
/// </summary>
/// <see cref="Marks"/> are tab symbols not played yet (PM, x, h/p, sl, LR, harm.) — shown in the tab strip.
public sealed record PhraseStep(NoteDuration Duration, IReadOnlyList<VoicingNote> Notes, bool Tied = false,
    Articulation? Technique = null, string? Marks = null)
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
/// A melody or riff: steps in time, each a note, a chord or a rest with a duration, played at a tempo,
/// in 4/4 or 3/4.
/// </summary>
public class Phrase : MusicElement
{
    public const int DefaultTempo = 100;

    private readonly List<PhraseStep> _steps;

    [JsonConstructor]
    public Phrase(IReadOnlyList<PhraseStep> steps, int tempo = DefaultTempo, int beatsPerBar = 4,
        IReadOnlyList<PhraseBar>? bars = null, string? title = null) : base(FirstPitchClass(steps))
    {
        _steps = steps.ToList();
        Tempo = tempo;
        BeatsPerBar = beatsPerBar;
        Bars = bars;
        Title = title;
        Validate();
    }

    /// <summary>Bars with their own time signatures (e.g. from a Guitar Pro file); null = all bars are BeatsPerBar/4.</summary>
    public IReadOnlyList<PhraseBar>? Bars { get; }

    /// <summary>Optional name, e.g. "Enter Sandman — Lead Guitar".</summary>
    public string? Title { get; }

    /// <summary>Where each bar starts, in whole notes (for bar lines).</summary>
    public IReadOnlyList<double> BarStarts(double untilLength)
    {
        var starts = new List<double>();
        if (Bars is { Count: > 0 } bars)
        {
            var t = 0.0;
            foreach (var b in bars) { starts.Add(t); t += b.Length; }
            starts.Add(t);
            return starts;
        }
        for (var t = 0.0; t <= untilLength + 1e-9; t += BarLength) starts.Add(t);
        return starts;
    }

    /// <summary>Quarter-note beats in a bar: 4 (4/4) or 3 (3/4).</summary>
    public int BeatsPerBar { get; }

    /// <summary>Length of a bar in whole notes (4/4 → 1, 3/4 → 0.75).</summary>
    [JsonIgnore]
    public double BarLength => BeatsPerBar / 4.0;

    public static Phrase Empty { get; } = new([]);

    public IReadOnlyList<PhraseStep> Steps => _steps;

    /// <summary>Beats (quarter notes) per minute.</summary>
    public int Tempo { get; }

    [JsonIgnore]
    public bool IsEmpty => _steps.Count == 0;

    /// <summary>Total length in whole notes.</summary>
    [JsonIgnore]
    public double Length => _steps.Sum(s => s.Duration.Value);

    [JsonIgnore]
    public int BarCount => Bars is { Count: > 0 } b ? b.Count : (int)Math.Ceiling(Length / BarLength - 1e-9);

    /// <summary>When each step starts, in whole notes from the beginning.</summary>
    public IReadOnlyList<double> StepStarts()
    {
        var starts = new List<double>();
        var t = 0.0;
        foreach (var s in _steps) { starts.Add(t); t += s.Duration.Value; }
        return starts;
    }

    [JsonIgnore]
    public override string Name => Title ?? (IsEmpty ? "Empty phrase" : $"Phrase · {BarCount} bar{(BarCount == 1 ? "" : "s")}");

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
            if (step.Tied)
            {
                player.Rest(ms); // the previous notes keep ringing
                continue;
            }
            if (step.Technique is { IsNone: false } technique && step.Notes.Count > 0)
            {
                var freqs = step.Notes.OrderBy(n => n.StringIndex).Select(n => Note.FrequencyOfMidi(n.Midi)).ToList();
                if (freqs.Count == 1) player.PlayTone(freqs[0], ms, technique);
                else player.PlayTogether(freqs, ms, technique);
                continue;
            }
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
            : $"{_steps.Count} steps, {BarCount} bar{(BarCount == 1 ? "" : "s")} of {BeatsPerBar}/4 at {Tempo} BPM: " +
              string.Join("  ·  ", _steps.Take(16).Select(s => (s.Tied ? "tie " : "") + (s.IsRest ? "rest" : string.Join("+", s.Notes.Select(n => NoteNames.ToName(n.PitchClass)))) + " " + s.Duration + (s.Technique is { IsNone: false } t ? " " + t.Mark : ""))) + (_steps.Count > 16 ? "  …" : "");

    public override void Validate()
    {
        base.Validate();
        if (Tempo is < 20 or > 300)
            throw new ArgumentOutOfRangeException(nameof(Tempo), Tempo, "Tempo must be 20–300 BPM");
        if (BeatsPerBar is < 2 or > 12)
            throw new ArgumentOutOfRangeException(nameof(BeatsPerBar), BeatsPerBar, "A bar must have 2–12 beats");
        if (_steps.Count > 0 && _steps[0].Tied)
            throw new EverpointException("The first step can't be tied: there is nothing before it");
        if (_steps.Any(s => s.Notes.GroupBy(n => n.StringIndex).Any(g => g.Count() > 1)))
            throw new EverpointException("A step can have only one note per string");
    }

    // ---- Editing: a phrase is immutable, every edit returns a new one ----

    public Phrase WithTempo(int tempo) => new(_steps, tempo, BeatsPerBar, Bars, Title);

    public Phrase WithMeter(int beatsPerBar) => new(_steps, Tempo, beatsPerBar, null, Title); // own bars are replaced by a regular meter

    /// <summary>Ties a step to the previous one (it takes over its notes) or unties it.</summary>
    public Phrase SetTied(int index, bool tied)
    {
        if (index <= 0 || index >= _steps.Count) return this;
        var step = _steps[index];
        var updated = tied
            ? step with { Tied = true, Notes = _steps[index - 1].Notes }
            : step with { Tied = false };
        return Replace(index, updated);
    }

    public Phrase Insert(int index, PhraseStep step)
    {
        var steps = _steps.ToList();
        steps.Insert(Math.Clamp(index, 0, steps.Count), step);
        return new Phrase(steps, Tempo, BeatsPerBar, Bars, Title);
    }

    public Phrase Replace(int index, PhraseStep step)
    {
        var steps = _steps.ToList();
        steps[index] = step;
        // tied steps after it hold the new notes
        for (var i = index + 1; i < steps.Count && steps[i].Tied; i++)
            steps[i] = steps[i] with { Notes = steps[i - 1].Notes };
        return new Phrase(steps, Tempo, BeatsPerBar, Bars, Title);
    }

    public Phrase RemoveAt(int index)
    {
        var steps = _steps.ToList();
        steps.RemoveAt(index);
        return new Phrase(steps, Tempo, BeatsPerBar, Bars, Title);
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
        }).ToList(), Tempo, BeatsPerBar, Bars, Title);
    }

    private static int FirstPitchClass(IReadOnlyList<PhraseStep> steps) =>
        steps.SelectMany(s => s.Notes).Select(n => n.PitchClass).DefaultIfEmpty(0).First();
}

/// <summary>A bar with its own time signature (6/8, 5/4 …) and optional section name ("Intro", "Solo").</summary>
public sealed record PhraseBar(int Numerator, int Denominator, string? Section = null)
{
    [JsonIgnore]
    public double Length => Numerator / (double)Denominator;

    public override string ToString() => $"{Numerator}/{Denominator}";
}
