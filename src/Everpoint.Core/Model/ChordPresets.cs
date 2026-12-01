namespace Everpoint.Core.Model;

/// <summary>A common chord type in one click: a quality plus the extensions that make it.</summary>
public sealed record ChordPreset(ChordQuality Quality, params IReadOnlyList<ChordExtension> Extensions)
{
    /// <summary>The chord symbol without a root: "maj7", "m7♭5", "7♯9".</summary>
    public string Symbol => new Chord(0, Quality, Extensions).Symbol;

    public bool Matches(Chord chord) =>
        chord.Quality == Quality && chord.Extensions.ToHashSet().SetEquals(Extensions);
}

/// <summary>The chords guitarists reach for most, as quick picks above the constructor.</summary>
public static class ChordPresets
{
    private const ChordQuality Maj = ChordQuality.Major, Min = ChordQuality.Minor;
    private const ChordExtension Six = ChordExtension.Sixth, Seven = ChordExtension.Seventh,
        Maj7 = ChordExtension.MajorSeventh, Nine = ChordExtension.Ninth, Eleven = ChordExtension.Eleventh,
        Thirteen = ChordExtension.Thirteenth;

    public static IReadOnlyList<ChordPreset> Common { get; } =
    [
        new(ChordQuality.Power),
        new(Maj, Seven), new(Maj, Maj7), new(Min, Seven), new(Min, Maj7),
        new(ChordQuality.Diminished, Seven), new(ChordQuality.Diminished, Six), new(ChordQuality.Augmented, Seven),
        new(Maj, Six), new(Min, Six), new(Maj, Nine), new(Min, Nine), new(Maj, Six, Nine),
        new(ChordQuality.Sus4, Seven),
        new(Maj, Seven, Nine), new(Maj, Maj7, Nine), new(Min, Seven, Nine),
        new(Maj, Seven, Nine, Eleven), new(Maj, Seven, Nine, Thirteen),
        new(Maj, Seven, ChordExtension.FlatNinth), new(Maj, Seven, ChordExtension.SharpNinth),
    ];
}
