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

    public static string DisplayName(this ChordQuality q) => q switch
    {
        ChordQuality.Major => "major",
        ChordQuality.Minor => "minor",
        ChordQuality.Diminished => "diminished",
        ChordQuality.Augmented => "augmented",
        ChordQuality.Sus2 => "suspended 2nd",
        ChordQuality.Sus4 => "suspended 4th",
        ChordQuality.Power => "power chord",
        _ => throw new ArgumentOutOfRangeException(nameof(q)),
    };

    public static string Mood(this ChordQuality q) => q switch
    {
        ChordQuality.Major => "bright, stable, happy",
        ChordQuality.Minor => "sad, serious, emotional",
        ChordQuality.Diminished => "tense, uneasy, wants to resolve",
        ChordQuality.Augmented => "dreamy, mysterious, unresolved",
        ChordQuality.Sus2 => "open, airy, neutral",
        ChordQuality.Sus4 => "suspended, expectant",
        ChordQuality.Power => "heavy, neutral: neither major nor minor (rock, metal)",
        _ => throw new ArgumentOutOfRangeException(nameof(q)),
    };
}
