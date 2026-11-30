namespace Everpoint.App.Controls;

/// <summary>A highlighted point drawn on the fretboard.</summary>
public sealed record FretDot(int StringIndex, int Fret, string Label, Everpoint.Core.Model.DegreeRole Role);

/// <summary>A string that has just been plucked at a fret. <see cref="Serial"/> makes every pluck a new value.</summary>
public sealed record SoundingString(IReadOnlyList<(int StringIndex, int Fret)> Strings, int Serial)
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
