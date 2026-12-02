using Everpoint.Core.Localization;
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
    public override string Name => Title ?? (IsEmpty ? CoreText.Phrase_Empty : Loc.Format(CoreText.Phrase_Name, Loc.Plural(CoreText.Plural_Bar, BarCount)));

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
        for (var i = 0; i < _steps.Count; i++)
        {
            var step = _steps[i];
            var ms = step.Duration.ToMilliseconds(Tempo);
            if (step.Tied || step.IsRest)
            {
                player.Rest(ms); // a rest, or a tie: the previous notes keep ringing
                continue;
            }
            // a note is held for its own length plus any steps tied to it
            var hold = ms;
            for (var j = i + 1; j < _steps.Count && _steps[j].Tied; j++) hold += _steps[j].Duration.ToMilliseconds(Tempo);
            var notes = step.Notes.OrderBy(n => n.StringIndex)
                .Select(n => new PlayedNote(Note.FrequencyOfMidi(n.Midi), n.StringIndex, hold, n.Style))
                .ToList();
            player.PlayNotes(notes, ms, step.Technique is { IsNone: false } t ? t : null);
        }
    }

    public override string Describe() =>
        IsEmpty
            ? CoreText.Phrase_HintEmpty
            : Loc.Format(CoreText.Phrase_Summary, Loc.Plural(CoreText.Plural_Step, _steps.Count), Loc.Plural(CoreText.Plural_Bar, BarCount), BeatsPerBar, Tempo) +
              string.Join("  ·  ", _steps.Take(16).Select(s => (s.Tied ? CoreText.Phrase_Tie + " " : "") + (s.IsRest ? CoreText.Phrase_Rest : string.Join("+", s.Notes.Select(n => NoteNames.ToName(n.PitchClass)))) + " " + s.Duration + (s.Technique is { IsNone: false } t ? " " + t.Mark : ""))) + (_steps.Count > 16 ? "  …" : "");

    public override void Validate()
    {
        base.Validate();
        if (Tempo is < 5 or > 600) // wide enough for practising at 10 % or 200 % speed
            throw new ArgumentOutOfRangeException(nameof(Tempo), Tempo, "Tempo must be 5–600 BPM");
        if (BeatsPerBar is < 2 or > 12)
            throw new ArgumentOutOfRangeException(nameof(BeatsPerBar), BeatsPerBar, "A bar must have 2–12 beats");
        if (_steps.Count > 0 && _steps[0].Tied)
            throw new EverpointException(CoreText.Error_FirstStepTied);
        if (_steps.Any(s => s.Notes.GroupBy(n => n.StringIndex).Any(g => g.Count() > 1)))
            throw new EverpointException(CoreText.Error_StepOneNotePerString);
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

    /// <summary>
    /// Steps <paramref name="first"/>…<paramref name="last"/> as a phrase of their own (for practising a part in a loop).
    /// A tie at the start is dropped: the slice starts with a fresh pluck.
    /// </summary>
    public Phrase Range(int first, int last)
    {
        first = Math.Clamp(first, 0, Math.Max(0, _steps.Count - 1));
        last = Math.Clamp(last, first, Math.Max(0, _steps.Count - 1));
        var steps = _steps.Skip(first).Take(last - first + 1).ToList();
        if (steps.Count > 0 && steps[0].Tied) steps[0] = steps[0] with { Tied = false };
        return new Phrase(steps, Tempo, BeatsPerBar, null, Title);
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
