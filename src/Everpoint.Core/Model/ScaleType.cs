using Everpoint.Core.Localization;

namespace Everpoint.Core.Model;

/// <summary>Every scale the app knows, in the order the picker shows them (saved by name, so the order may change).</summary>
public enum ScaleType
{
    // modes of the major scale
    Major, Dorian, Phrygian, Lydian, Mixolydian, NaturalMinor, Locrian,
    // modes of the melodic minor
    MelodicMinor, DorianFlat2, LydianAugmented, LydianDominant, MixolydianFlat6, LocrianNatural2, Altered,
    // modes of the harmonic minor
    HarmonicMinor, LocrianNatural6, IonianSharp5, DorianSharp4, PhrygianDominant, LydianSharp2, Ultralocrian,
    // pentatonics and blues
    MajorPentatonic, MinorPentatonic, DominantPentatonic, MinorSixthPentatonic, Blues, MajorBlues,
    // symmetric
    WholeTone, DiminishedHalfWhole, DiminishedWholeHalf, Augmented,
    // bebop
    BebopMajor, BebopDominant, BebopDorian,
    // world
    HungarianMinor, DoubleHarmonic, Hirajoshi, InSen,
}

/// <summary>Families the picker groups scales by.</summary>
public enum ScaleFamily { MajorModes, MelodicMinorModes, HarmonicMinorModes, PentatonicBlues, Symmetric, Bebop, World }

/// <summary>
/// Everything about one scale type. The formula is written the way musicians write it ("1 2 ♭3 4 5 ♭6 ♭7"):
/// the semitones AND the degree names both come from it, so Lydian shows ♯4 (not ♭5) and Altered shows ♯9 as ♯2.
/// </summary>
public sealed record ScaleSpec(ScaleFamily Family, string Spelling)
{
    /// <summary>Degree names in order: "1", "2", "♭3" …</summary>
    public IReadOnlyList<string> DegreeLabels { get; } = Spelling.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Steps from the root in semitones, parsed from the degree names.</summary>
    public IReadOnlyList<int> Formula { get; } =
        Spelling.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Degrees.Semitones).ToList();
}

public static class ScaleTypeInfo
{
    private static readonly Dictionary<ScaleType, ScaleSpec> Specs = new()
    {
        [ScaleType.Major] = new(ScaleFamily.MajorModes, "1 2 3 4 5 6 7"),
        [ScaleType.Dorian] = new(ScaleFamily.MajorModes, "1 2 ♭3 4 5 6 ♭7"),
        [ScaleType.Phrygian] = new(ScaleFamily.MajorModes, "1 ♭2 ♭3 4 5 ♭6 ♭7"),
        [ScaleType.Lydian] = new(ScaleFamily.MajorModes, "1 2 3 ♯4 5 6 7"),
        [ScaleType.Mixolydian] = new(ScaleFamily.MajorModes, "1 2 3 4 5 6 ♭7"),
        [ScaleType.NaturalMinor] = new(ScaleFamily.MajorModes, "1 2 ♭3 4 5 ♭6 ♭7"),
        [ScaleType.Locrian] = new(ScaleFamily.MajorModes, "1 ♭2 ♭3 4 ♭5 ♭6 ♭7"),

        [ScaleType.MelodicMinor] = new(ScaleFamily.MelodicMinorModes, "1 2 ♭3 4 5 6 7"),
        [ScaleType.DorianFlat2] = new(ScaleFamily.MelodicMinorModes, "1 ♭2 ♭3 4 5 6 ♭7"),
        [ScaleType.LydianAugmented] = new(ScaleFamily.MelodicMinorModes, "1 2 3 ♯4 ♯5 6 7"),
        [ScaleType.LydianDominant] = new(ScaleFamily.MelodicMinorModes, "1 2 3 ♯4 5 6 ♭7"),
        [ScaleType.MixolydianFlat6] = new(ScaleFamily.MelodicMinorModes, "1 2 3 4 5 ♭6 ♭7"),
        [ScaleType.LocrianNatural2] = new(ScaleFamily.MelodicMinorModes, "1 2 ♭3 4 ♭5 ♭6 ♭7"),
        [ScaleType.Altered] = new(ScaleFamily.MelodicMinorModes, "1 ♭2 ♯2 3 ♭5 ♯5 ♭7"),

        [ScaleType.HarmonicMinor] = new(ScaleFamily.HarmonicMinorModes, "1 2 ♭3 4 5 ♭6 7"),
        [ScaleType.LocrianNatural6] = new(ScaleFamily.HarmonicMinorModes, "1 ♭2 ♭3 4 ♭5 6 ♭7"),
        [ScaleType.IonianSharp5] = new(ScaleFamily.HarmonicMinorModes, "1 2 3 4 ♯5 6 7"),
        [ScaleType.DorianSharp4] = new(ScaleFamily.HarmonicMinorModes, "1 2 ♭3 ♯4 5 6 ♭7"),
        [ScaleType.PhrygianDominant] = new(ScaleFamily.HarmonicMinorModes, "1 ♭2 3 4 5 ♭6 ♭7"),
        [ScaleType.LydianSharp2] = new(ScaleFamily.HarmonicMinorModes, "1 ♯2 3 ♯4 5 6 7"),
        [ScaleType.Ultralocrian] = new(ScaleFamily.HarmonicMinorModes, "1 ♭2 ♭3 ♭4 ♭5 ♭6 ♭♭7"),

        [ScaleType.MajorPentatonic] = new(ScaleFamily.PentatonicBlues, "1 2 3 5 6"),
        [ScaleType.MinorPentatonic] = new(ScaleFamily.PentatonicBlues, "1 ♭3 4 5 ♭7"),
        [ScaleType.DominantPentatonic] = new(ScaleFamily.PentatonicBlues, "1 2 3 5 ♭7"),
        [ScaleType.MinorSixthPentatonic] = new(ScaleFamily.PentatonicBlues, "1 ♭3 4 5 6"),
        [ScaleType.Blues] = new(ScaleFamily.PentatonicBlues, "1 ♭3 4 ♭5 5 ♭7"),
        [ScaleType.MajorBlues] = new(ScaleFamily.PentatonicBlues, "1 2 ♭3 3 5 6"),

        [ScaleType.WholeTone] = new(ScaleFamily.Symmetric, "1 2 3 ♯4 ♯5 ♭7"),
        [ScaleType.DiminishedHalfWhole] = new(ScaleFamily.Symmetric, "1 ♭2 ♯2 3 ♯4 5 6 ♭7"),
        [ScaleType.DiminishedWholeHalf] = new(ScaleFamily.Symmetric, "1 2 ♭3 4 ♭5 ♭6 6 7"),
        [ScaleType.Augmented] = new(ScaleFamily.Symmetric, "1 ♯2 3 5 ♯5 7"),

        [ScaleType.BebopMajor] = new(ScaleFamily.Bebop, "1 2 3 4 5 ♯5 6 7"),
        [ScaleType.BebopDominant] = new(ScaleFamily.Bebop, "1 2 3 4 5 6 ♭7 7"),
        [ScaleType.BebopDorian] = new(ScaleFamily.Bebop, "1 2 ♭3 3 4 5 6 ♭7"),

        [ScaleType.HungarianMinor] = new(ScaleFamily.World, "1 2 ♭3 ♯4 5 ♭6 7"),
        [ScaleType.DoubleHarmonic] = new(ScaleFamily.World, "1 ♭2 3 4 5 ♭6 7"),
        [ScaleType.Hirajoshi] = new(ScaleFamily.World, "1 2 ♭3 5 ♭6"),
        [ScaleType.InSen] = new(ScaleFamily.World, "1 ♭2 4 5 ♭7"),
    };

    public static ScaleSpec Spec(this ScaleType t) =>
        Specs.TryGetValue(t, out var spec) ? spec : throw new ArgumentOutOfRangeException(nameof(t));

    /// <summary>Steps from the root in semitones.</summary>
    public static IReadOnlyList<int> Formula(this ScaleType t) => t.Spec().Formula;

    /// <summary>Lower-case name used inside "A minor pentatonic" (from the resources: English or Ukrainian).</summary>
    public static string DisplayName(this ScaleType t) => Loc.Get($"Scale_{t}");

    /// <summary>How the scale feels, as a sentence fragment starting with a capital.</summary>
    public static string Mood(this ScaleType t) => Loc.Get($"ScaleMood_{t}");

    public static ScaleFamily Family(this ScaleType t) => t.Spec().Family;

    public static string DisplayName(this ScaleFamily f) => Loc.Get($"ScaleFamily_{f}");
}
