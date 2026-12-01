using Everpoint.Core.Localization;

namespace Everpoint.Core.Model;

public enum ChordQuality { Major, Minor, Diminished, Augmented, Sus2, Sus4, Power }

public static class ChordQualityInfo
{
    public static IReadOnlyList<int> Formula(this ChordQuality q) => q switch
    {
        ChordQuality.Major => [0, 4, 7],
        ChordQuality.Minor => [0, 3, 7],
        ChordQuality.Diminished => [0, 3, 6],
        ChordQuality.Augmented => [0, 4, 8],
        ChordQuality.Sus2 => [0, 2, 7],
        ChordQuality.Sus4 => [0, 5, 7],
        ChordQuality.Power => [0, 7],
        _ => throw new ArgumentOutOfRangeException(nameof(q)),
    };

    public static string Suffix(this ChordQuality q) => q switch
    {
        ChordQuality.Major => "",
        ChordQuality.Minor => "m",
        ChordQuality.Diminished => "dim",
        ChordQuality.Augmented => "aug",
        ChordQuality.Sus2 => "sus2",
        ChordQuality.Sus4 => "sus4",
        ChordQuality.Power => "5",
        _ => throw new ArgumentOutOfRangeException(nameof(q)),
    };

    public static string DisplayName(this ChordQuality q) => Loc.Get($"Chord_{q}");

    public static string Mood(this ChordQuality q) => Loc.Get($"ChordMood_{q}");
}
