namespace Everpoint.Core.Model;

public enum ScaleType
{
    Major, NaturalMinor, HarmonicMinor, MajorPentatonic, MinorPentatonic, Blues, Dorian, Mixolydian, Lydian,
}

public static class ScaleTypeInfo
{
    /// <summary>Steps from the root in semitones.</summary>
    public static IReadOnlyList<int> Formula(this ScaleType t) => t switch
    {
        ScaleType.Major => [0, 2, 4, 5, 7, 9, 11],
        ScaleType.NaturalMinor => [0, 2, 3, 5, 7, 8, 10],
        ScaleType.HarmonicMinor => [0, 2, 3, 5, 7, 8, 11],
        ScaleType.MajorPentatonic => [0, 2, 4, 7, 9],
        ScaleType.MinorPentatonic => [0, 3, 5, 7, 10],
        ScaleType.Blues => [0, 3, 5, 6, 7, 10],
        ScaleType.Dorian => [0, 2, 3, 5, 7, 9, 10],
        ScaleType.Mixolydian => [0, 2, 4, 5, 7, 9, 10],
        ScaleType.Lydian => [0, 2, 4, 6, 7, 9, 11],
        _ => throw new ArgumentOutOfRangeException(nameof(t)),
    };

    public static string DisplayName(this ScaleType t) => t switch
    {
        ScaleType.Major => "major",
        ScaleType.NaturalMinor => "natural minor",
        ScaleType.HarmonicMinor => "harmonic minor",
        ScaleType.MajorPentatonic => "major pentatonic",
        ScaleType.MinorPentatonic => "minor pentatonic",
        ScaleType.Blues => "blues",
        ScaleType.Dorian => "dorian",
        ScaleType.Mixolydian => "mixolydian",
        ScaleType.Lydian => "lydian",
        _ => throw new ArgumentOutOfRangeException(nameof(t)),
    };

    public static string Mood(this ScaleType t) => t switch
    {
        ScaleType.Major => "bright, happy, simple",
        ScaleType.NaturalMinor => "sad, calm, reflective",
        ScaleType.HarmonicMinor => "dramatic, oriental, classical",
        ScaleType.MajorPentatonic => "cheerful, country, folk",
        ScaleType.MinorPentatonic => "blues, rock, a bit sad",
        ScaleType.Blues => "gritty, soulful, bluesy",
        ScaleType.Dorian => "cool, jazzy, minor but hopeful",
        ScaleType.Mixolydian => "laid-back, rock, bluesy major",
        ScaleType.Lydian => "dreamy, floating, cinematic",
        _ => throw new ArgumentOutOfRangeException(nameof(t)),
    };
}
