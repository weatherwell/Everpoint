namespace Everpoint.App.Controls;

/// <summary>
/// Where things are on the neck, as fractions of the neck area (0 = left/top, 1 = right/bottom).
/// The same numbers drive drawing <i>and</i> click detection, so dots, strings and clicks always line up
/// with the picture underneath.
/// </summary>
/// <param name="FretLines">Nut (index 0) and every fret wire (1 … FretCount), as fractions of the width.</param>
/// <param name="TopAtNut">Top edge of the fingerboard at the nut.</param>
/// <param name="TopAtEnd">Top edge at the far (right) end — necks get wider towards the body.</param>
/// <param name="BottomAtNut">Bottom edge at the nut.</param>
/// <param name="BottomAtEnd">Bottom edge at the far end.</param>
/// <param name="StringInset">Gap between an outer string and the edge, as a fraction of the local neck width.</param>
public sealed record NeckGeometry(
    IReadOnlyList<double> FretLines,
    double TopAtNut, double TopAtEnd,
    double BottomAtNut, double BottomAtEnd,
    double StringInset)
{
    public int FretCount => FretLines.Count - 1;

    /// <summary>Straight neck with real-guitar fret spacing (each fret 2^(1/12) narrower), for drawing without a picture.</summary>
    public static NeckGeometry Procedural(int fretCount)
    {
        var total = 1 - Math.Pow(2, -(fretCount + 0.5) / 12.0); // half a fret of room after the last one
        var lines = Enumerable.Range(0, fretCount + 1).Select(n => (1 - Math.Pow(2, -n / 12.0)) / total).ToList();
        return new NeckGeometry(lines, 0, 0, 1, 1, StringInset: 1.0 / 12);
    }
}
