namespace Everpoint.Core.Model;

/// <summary>One point on the fretboard. StringIndex 0 is the lowest string; fret 0 is the open string.</summary>
public readonly record struct FretPosition(int StringIndex, int Fret, int PitchClass, string? Degree = null);
