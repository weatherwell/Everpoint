namespace Everpoint.App.Controls;

/// <summary>
/// The neck picture in Assets/fretboard.webp and its measurements.
/// Numbers come from <c>tools/measure_neck.py</c>; re-run it if the picture changes.
/// </summary>
public static class NeckArtwork
{
    public static readonly Uri Image = new("avares://Everpoint.App/Assets/fretboard.webp");

    /// <summary>Shown in its own proportions (2172 × 254), no stretching.</summary>
    public const double VerticalStretch = 1.0;

    // 2172x254px, nut at 35.5px, 24 frets
    public static readonly NeckGeometry Geometry = new(
        FretLines:
        [
            0.0163, 0.0852, 0.1510, 0.2171, 0.2762, 0.3343, 0.3863, 0.4392, 0.4876, 0.5348, 0.5785, 0.6206, 0.6602,
            0.6966, 0.7314, 0.7647, 0.7960, 0.8248, 0.8527, 0.8791, 0.9038, 0.9277, 0.9503, 0.9719, 0.9915,
        ],
        TopAtNut: 0.0666, TopAtEnd: 0.0,
        BottomAtNut: 0.9233, BottomAtEnd: 1.0,
        StringInset: 0.075);
}
