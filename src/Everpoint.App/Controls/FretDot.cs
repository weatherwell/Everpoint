using Everpoint.Core.Model;

namespace Everpoint.App.Controls;

/// <summary>A highlighted point drawn on the fretboard.</summary>
/// <param name="IsGhost">Drawn faintly: part of the phrase, but not the step being edited or played.</param>
/// <param name="Degree">Scale degree 1…7 — picks the dot colour.</param>
/// <param name="Finger">The fretting finger written for it ("1"…"4", "T"), shown beside the dot; empty = none.</param>
/// <param name="SlideFrom">Slid into from this fret: the dot flies here from there as it appears; null = it just appears.</param>
public sealed record FretDot(int StringIndex, int Fret, string Label, int Degree, bool IsGhost = false, string Finger = "", int? SlideFrom = null);

/// <summary>A string that has just been plucked at a fret. <see cref="Serial"/> makes every pluck a new value.</summary>
/// <param name="Techniques">Bends / vibrato to animate, by string (null = plain plucks).</param>
/// <param name="NoteSeconds">How long the note lasts (a release happens near its end).</param>
public sealed record SoundingString(IReadOnlyList<(int StringIndex, int Fret)> Strings, int Serial,
    IReadOnlyDictionary<int, Articulation>? Techniques = null, double NoteSeconds = 0)
{
    /// <summary>The notes of a step, each with its own bend.</summary>
    public static SoundingString Of(PhraseStep step, int serial, double noteSeconds)
    {
        var bent = step.Notes.Where(n => n is { Fret: > 0, Technique.IsNone: false }).ToDictionary(n => n.StringIndex, n => n.Technique!);
        return new([.. step.Notes.Select(n => (n.StringIndex, n.Fret))], serial, bent.Count > 0 ? bent : null, noteSeconds);
    }

    public SoundingString(int stringIndex, int fret, int serial) : this([(stringIndex, fret)], serial) { }

    public int StringIndex => Strings[0].StringIndex;
    public int Fret => Strings[0].Fret;
}

public sealed class FretMenuRequestedEventArgs(int stringIndex, int fret) : EventArgs
{
    public int StringIndex { get; } = stringIndex;
    public int Fret { get; } = fret;
}
