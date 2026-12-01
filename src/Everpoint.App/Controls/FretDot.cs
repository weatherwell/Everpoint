namespace Everpoint.App.Controls;

/// <summary>A highlighted point drawn on the fretboard.</summary>
/// <param name="IsGhost">Drawn faintly: part of the phrase, but not the step being edited or played.</param>
/// <param name="Degree">Scale degree 1…7 — picks the dot colour.</param>
public sealed record FretDot(int StringIndex, int Fret, string Label, int Degree, bool IsGhost = false);

/// <summary>A string that has just been plucked at a fret. <see cref="Serial"/> makes every pluck a new value.</summary>
/// <param name="Technique">Bend / vibrato to animate on the string (null = a plain pluck).</param>
/// <param name="NoteSeconds">How long the note lasts (a release happens near its end).</param>
public sealed record SoundingString(IReadOnlyList<(int StringIndex, int Fret)> Strings, int Serial,
    Everpoint.Core.Model.Articulation? Technique = null, double NoteSeconds = 0)
{
    public SoundingString(int stringIndex, int fret, int serial) : this([(stringIndex, fret)], serial) { }

    public int StringIndex => Strings[0].StringIndex;
    public int Fret => Strings[0].Fret;
}

public sealed class FretMenuRequestedEventArgs(int stringIndex, int fret) : EventArgs
{
    public int StringIndex { get; } = stringIndex;
    public int Fret { get; } = fret;
}
