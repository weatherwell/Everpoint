namespace Everpoint.App.Controls;

/// <summary>A highlighted point drawn on the fretboard.</summary>
public sealed record FretDot(int StringIndex, int Fret, string Label, bool IsRoot);
