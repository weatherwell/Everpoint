namespace Everpoint.App.Controls;

/// <summary>
/// The neck picture in Assets/fretboard.png and its measurements.
/// Numbers come from <c>tools/measure_neck.py</c>; re-run it if the picture changes.
/// </summary>
public static class NeckArtwork
{
    public static readonly Uri Image = new("avares://Everpoint.App/Assets/fretboard.png");

    /// <summary>The picture is rather flat (2171 × 248); stretch it this much vertically so strings aren't cramped.</summary>
    public const double VerticalStretch = 1.3;

    // 2171x248px, nut at 37.5px, 24 frets
    public static readonly NeckGeometry Geometry = new(
        FretLines:
        [
            0.0173, 0.0866, 0.1534, 0.2179, 0.2784, 0.3356, 0.3888, 0.4394, 0.4873, 0.5334, 0.5774, 0.6191, 0.6587,
            0.6960, 0.7315, 0.7651, 0.7971, 0.8263, 0.8544, 0.8807, 0.9056, 0.9295, 0.9516, 0.9726, 0.9924,
        ],
        TopAtNut: 0.1139, TopAtEnd: 0.0016,
        BottomAtNut: 0.8303, BottomAtEnd: 0.9936,
        StringInset: 0.075);
}
