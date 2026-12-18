using Everpoint.Core.Localization;
using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>
/// One step of a melody: notes that start together (none = a rest) and how long they last.
/// A <see cref="Tied"/> step continues the previous step's notes without striking them again.
/// Every note is played its own way (<see cref="VoicingNote.Style"/>, <see cref="VoicingNote.Technique"/>);
/// <see cref="Technique"/> is a bend or vibrato for all of them at once, which a phrase hands on to its notes.
/// </summary>
/// <see cref="Marks"/> are tab symbols not played yet (PM, x, h/p, sl, LR, harm.) — shown in the tab strip.
public sealed record PhraseStep(NoteDuration Duration, IReadOnlyList<VoicingNote> Notes, bool Tied = false,
    Articulation? Technique = null, string? Marks = null)
{
    [JsonIgnore]
    public bool IsRest => Notes.Count == 0;

    /// <summary>A finger holds at least one of the notes: only then the string can be bent or shaken. An open string can't.</summary>
    [JsonIgnore]
    public bool CanBend => Notes.Any(n => n.Fret > 0);

    /// <summary>Strummed from the thinnest string to the thickest (only for listening in Theory, never saved).</summary>
    [JsonIgnore]
    public bool Upstroke { get; init; }

    /// <summary>The notes in the order the strum reaches them.</summary>
    [JsonIgnore]
    public IEnumerable<VoicingNote> Strummed =>
        Upstroke ? Notes.OrderByDescending(n => n.StringIndex) : Notes.OrderBy(n => n.StringIndex);

    public static PhraseStep Rest(NoteDuration duration) => new(duration, []);

    /// <summary>Puts a note on a string (replacing the one there) or takes it off — like a voicing.</summary>
    public PhraseStep Toggle(Fretboard board, int stringIndex, int fret)
    {
        var existing = Notes.FirstOrDefault(n => n.StringIndex == stringIndex);
        var rest = Notes.Where(n => n.StringIndex != stringIndex).ToList();
        if (existing is null || existing.Fret != fret)
            // the finger moves along the string: the note is still bent the same way
            rest.Add(new VoicingNote(stringIndex, fret, board.GetMidiAt(stringIndex, fret), Technique: existing?.Technique));
        return WithNotes(rest.OrderBy(n => n.StringIndex).ToList());
    }

    /// <summary>The same step with other notes; its marks follow them.</summary>
    public PhraseStep WithNotes(IReadOnlyList<VoicingNote> notes)
    {
        var marks = notes.SelectMany(n => n.Style?.Marks ?? []).Distinct().ToList();
        return this with { Notes = notes, Marks = marks.Count == 0 ? null : string.Join(" ", marks) };
    }

    /// <summary>
    /// "h" or "p" for a note sounded without a pick: pulled off when the note before it on the string is higher,
    /// hammered on otherwise. Null for any other note.
    /// </summary>
    public static string? LegatoMark(VoicingNote note, PhraseStep? before) =>
        note.Style is not { Legato: true, SlideFrom: 0 } ? null
        : before?.Notes.FirstOrDefault(n => n.StringIndex == note.StringIndex) is { } from && from.Fret > note.Fret ? "p" : "h";

    /// <summary>Bends and vibrato on the notes themselves: only where a finger holds the string, and never on a tie.</summary>
    internal PhraseStep TechniqueOnNotes()
    {
        if (Technique is null && Notes.All(n => n.Technique is null || !Tied && n is { Fret: > 0, Technique.IsNone: false })) return this;
        return this with
        {
            Technique = null,
            Notes = Notes.Select(n => n with
            {
                Technique = !Tied && n.Fret > 0 && (n.Technique ?? Technique) is { IsNone: false } own ? own : null,
            }).ToList(),
        };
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
        _steps = steps.Select(s => s.TechniqueOnNotes()).ToList();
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
    public double Length => StepTimes[^1];

    [JsonIgnore]
    public int BarCount => Bars is { Count: > 0 } b ? b.Count : (int)Math.Ceiling(Length / BarLength - 1e-9);

    // ---- Time: whole notes ↔ seconds, following tempo changes between bars ----

    // A phrase never changes, so its timeline is worked out once: a song asks for it many times a second while it plays.
    private double[]? _stepTimes;
    private (double[] Whole, double[] Seconds)? _barTimes;

    /// <summary>Where each step starts, in whole notes, and after the last one the end of the phrase.</summary>
    private double[] StepTimes
    {
        get
        {
            if (_stepTimes is { } known) return known;
            var times = new double[_steps.Count + 1];
            for (var i = 0; i < _steps.Count; i++) times[i + 1] = times[i] + _steps[i].Duration.Value;
            return _stepTimes = times;
        }
    }

    /// <summary>Where each bar starts, in whole notes and in seconds.</summary>
    private (double[] Whole, double[] Seconds) BarTimes(IReadOnlyList<PhraseBar> bars)
    {
        if (_barTimes is { } known) return known;
        var whole = new double[bars.Count];
        var seconds = new double[bars.Count];
        for (var i = 1; i < bars.Count; i++)
        {
            var before = bars[i - 1];
            whole[i] = whole[i - 1] + before.Length;
            seconds[i] = seconds[i - 1] + before.Length * 240.0 / (Tempo * before.TempoScale);
        }
        _barTimes = (whole, seconds);
        return (whole, seconds);
    }

    /// <summary>The last of the ascending <paramref name="starts"/> that isn't after <paramref name="position"/> (the first one at least).</summary>
    private static int LastAt(double[] starts, double position)
    {
        var i = Array.BinarySearch(starts, position);
        if (i < 0) return Math.Max(0, ~i - 1);
        while (i + 1 < starts.Length && starts[i + 1] <= position) i++;
        return i;
    }

    /// <summary>The step sounding at a position in whole notes; −1 before the start or without steps.</summary>
    public int StepAt(double whole) => _steps.Count == 0 || whole < 0 ? -1 : Math.Min(LastAt(StepTimes, whole), _steps.Count - 1);

    /// <summary>Tempo (quarter notes per minute) at a position in whole notes.</summary>
    public double TempoAt(double whole)
    {
        if (Bars is not { Count: > 0 } bars) return Tempo;
        return Tempo * bars[LastAt(BarTimes(bars).Whole, whole + 1e-9)].TempoScale;
    }

    /// <summary>Seconds from the start to a position in whole notes.</summary>
    public double SecondsAt(double whole)
    {
        if (Bars is not { Count: > 0 } bars) return whole * 240.0 / Tempo;
        if (whole <= 0) return 0;
        var times = BarTimes(bars);
        var i = LastAt(times.Whole, whole);
        return times.Seconds[i] + (whole - times.Whole[i]) * 240.0 / (Tempo * bars[i].TempoScale);
    }

    /// <summary>Position in whole notes after some seconds (the inverse of <see cref="SecondsAt"/>).</summary>
    public double WholeAt(double seconds)
    {
        if (Bars is not { Count: > 0 } bars) return seconds * Tempo / 240.0;
        var times = BarTimes(bars);
        var i = LastAt(times.Seconds, seconds);
        return times.Whole[i] + (seconds - times.Seconds[i]) * Tempo * bars[i].TempoScale / 240.0;
    }

    /// <summary>Milliseconds between two positions (rounded on the timeline, so long songs don't drift).</summary>
    private int MsBetween(double from, double to) =>
        (int)Math.Round(SecondsAt(to) * 1000) - (int)Math.Round(SecondsAt(from) * 1000);

    /// <summary>When each step starts, in whole notes from the beginning.</summary>
    public IReadOnlyList<double> StepStarts() => new ArraySegment<double>(StepTimes, 0, _steps.Count);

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
        var starts = StepStarts();
        for (var i = 0; i < _steps.Count; i++)
        {
            var step = _steps[i];
            var ms = MsBetween(starts[i], starts[i] + step.Duration.Value);
            if (step.Tied || step.IsRest)
            {
                player.Rest(ms); // a rest, or a tie: the previous notes keep ringing
                continue;
            }
            // a note is held for its own length plus any steps tied to it
            var last = i;
            while (last + 1 < _steps.Count && _steps[last + 1].Tied) last++;
            var hold = MsBetween(starts[i], starts[last] + _steps[last].Duration.Value);
            var notes = step.Strummed
                .Select(n => new PlayedNote(Note.FrequencyOfMidi(n.Midi), n.StringIndex, hold, Held(n, last), IsOpen: n.Fret == 0, n.Technique))
                .ToList();
            player.PlayNotes(notes, ms);
        }
    }

    /// <summary>The style of a note held through ties up to step <paramref name="last"/>: a slide away is written where it ends.</summary>
    private NoteStyle? Held(VoicingNote note, int last) =>
        _steps[last] is { Tied: true } end && end.Notes.FirstOrDefault(n => n.StringIndex == note.StringIndex)?.Style is { SlideOut: not 0 and var away }
            ? (note.Style ?? new NoteStyle()) with { SlideOut = away }
            : note.Style;

    public override string Describe() =>
        IsEmpty
            ? CoreText.Phrase_HintEmpty
            : Loc.Format(CoreText.Phrase_Summary, Loc.Plural(CoreText.Plural_Step, _steps.Count), Loc.Plural(CoreText.Plural_Bar, BarCount), BeatsPerBar, Tempo) +
              string.Join("  ·  ", _steps.Take(16).Select(s => (s.Tied ? CoreText.Phrase_Tie + " " : "") + (s.IsRest ? CoreText.Phrase_Rest : string.Join("+", s.Notes.Select(n => NoteNames.ToName(n.PitchClass)))) + " " + s.Duration + string.Concat(s.Notes.Select(n => n.Technique?.Mark).OfType<string>().Distinct().Select(m => " " + m)))) + (_steps.Count > 16 ? "  …" : "");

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

    public Phrase WithTempo(int tempo) => new(_steps, tempo, BeatsPerBar, Bars, Title) { _beats = _beats };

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

    /// <summary>Copied steps put in at <paramref name="index"/>; a tie at their start is dropped (nothing before them to hold).</summary>
    public Phrase InsertRange(int index, IReadOnlyList<PhraseStep> steps)
    {
        var all = _steps.ToList();
        index = Math.Clamp(index, 0, all.Count);
        all.InsertRange(index, steps.Select((s, i) => i == 0 && s.Tied ? s with { Tied = false } : s));
        return new Phrase(all, Tempo, BeatsPerBar, Bars, Title);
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
        if (steps.Count == 0) return new Phrase(steps, Tempo, BeatsPerBar, null, Title);
        double from = StepTimes[first], to = StepTimes[last + 1];
        // the part may begin and end inside a bar: what is left of each bar keeps its tempo…
        List<PhraseBar>? bars = null;
        if (Bars is { Count: > 0 } own)
        {
            bars = [];
            var starts = BarTimes(own).Whole;
            for (var i = 0; i < own.Count; i++)
            {
                var length = Math.Min(to, i + 1 < own.Count ? starts[i + 1] : Math.Max(to, starts[i] + own[i].Length)) - Math.Max(from, starts[i]);
                if (length > 1e-6) bars.Add(new PhraseBar((int)Math.Round(length * FinestBeat), FinestBeat, TempoScale: own[i].TempoScale));
            }
        }
        return new Phrase(steps, Tempo, BeatsPerBar, bars, Title)
        {
            // …and the metronome its place in it
            _beats = Beats().Where(b => b.At > from - 1e-9 && b.At < to - 1e-9).Select(b => (b.At - from, b.First)).ToList(),
        };
    }

    /// <summary>A whole note in parts so small that any duration is a whole number of them (128ths, triplets, quintuplets, septuplets).</summary>
    private const int FinestBeat = 128 * 3 * 5 * 7;

    private IReadOnlyList<(double At, bool First)>? _beats; // of a part that may begin inside a bar

    /// <summary>The metronome's beats, in whole notes; First = the bar begins there.</summary>
    public IEnumerable<(double At, bool First)> Beats()
    {
        if (_beats is not null) return _beats;
        return Counted();

        IEnumerable<(double, bool)> Counted()
        {
            var t = 0.0;
            for (var bar = 0; t < Length - 1e-9; bar++)
            {
                if (Bars is { Count: > 0 } own && bar >= own.Count) yield break;
                var (beats, unit) = Bars is { Count: > 0 } bars ? (bars[bar].Numerator, bars[bar].Denominator) : (BeatsPerBar, 4);
                for (var b = 0; b < beats && t + b / (double)unit < Length - 1e-9; b++) yield return (t + b / (double)unit, b == 0);
                t += beats / (double)unit;
            }
        }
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

/// <summary>
/// A bar with its own time signature (6/8, 5/4 …), optional section name ("Intro", "Solo") and tempo:
/// <see cref="TempoScale"/> × the phrase's tempo, so a song that speeds up keeps doing so at any practice speed.
/// </summary>
public sealed record PhraseBar(int Numerator, int Denominator, string? Section = null, double TempoScale = 1)
{
    [JsonIgnore]
    public double Length => Numerator / (double)Denominator;

    public override string ToString() => $"{Numerator}/{Denominator}";
}
