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
public sealed record ScaleSpec(ScaleFamily Family, string Name, string Spelling, string Mood)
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
        [ScaleType.Major] = new(ScaleFamily.MajorModes, "major", "1 2 3 4 5 6 7", "bright, happy, simple"),
        [ScaleType.Dorian] = new(ScaleFamily.MajorModes, "dorian", "1 2 ♭3 4 5 6 ♭7", "cool, jazzy, minor but hopeful"),
        [ScaleType.Phrygian] = new(ScaleFamily.MajorModes, "phrygian", "1 ♭2 ♭3 4 5 ♭6 ♭7", "dark, Spanish, metal"),
        [ScaleType.Lydian] = new(ScaleFamily.MajorModes, "lydian", "1 2 3 ♯4 5 6 7", "dreamy, floating, cinematic"),
        [ScaleType.Mixolydian] = new(ScaleFamily.MajorModes, "mixolydian", "1 2 3 4 5 6 ♭7", "laid-back, rock, bluesy major"),
        [ScaleType.NaturalMinor] = new(ScaleFamily.MajorModes, "natural minor", "1 2 ♭3 4 5 ♭6 ♭7", "sad, calm, reflective"),
        [ScaleType.Locrian] = new(ScaleFamily.MajorModes, "locrian", "1 ♭2 ♭3 4 ♭5 ♭6 ♭7", "unstable, eerie, rarely resolves"),

        [ScaleType.MelodicMinor] = new(ScaleFamily.MelodicMinorModes, "melodic minor", "1 2 ♭3 4 5 6 7", "smooth, jazzy minor"),
        [ScaleType.DorianFlat2] = new(ScaleFamily.MelodicMinorModes, "dorian ♭2", "1 ♭2 ♭3 4 5 6 ♭7", "dark, exotic, jazzy"),
        [ScaleType.LydianAugmented] = new(ScaleFamily.MelodicMinorModes, "lydian augmented", "1 2 3 ♯4 ♯5 6 7", "bright, strange, hovering"),
        [ScaleType.LydianDominant] = new(ScaleFamily.MelodicMinorModes, "lydian dominant", "1 2 3 ♯4 5 6 ♭7", "playful, fusion, cartoon-like"),
        [ScaleType.MixolydianFlat6] = new(ScaleFamily.MelodicMinorModes, "mixolydian ♭6", "1 2 3 4 5 ♭6 ♭7", "bittersweet, epic"),
        [ScaleType.LocrianNatural2] = new(ScaleFamily.MelodicMinorModes, "locrian ♮2", "1 2 ♭3 4 ♭5 ♭6 ♭7", "tense, for half-diminished chords"),
        [ScaleType.Altered] = new(ScaleFamily.MelodicMinorModes, "altered", "1 ♭2 ♯2 3 ♭5 ♯5 ♭7", "maximum tension over a dominant chord"),

        [ScaleType.HarmonicMinor] = new(ScaleFamily.HarmonicMinorModes, "harmonic minor", "1 2 ♭3 4 5 ♭6 7", "dramatic, oriental, classical"),
        [ScaleType.LocrianNatural6] = new(ScaleFamily.HarmonicMinorModes, "locrian ♮6", "1 ♭2 ♭3 4 ♭5 6 ♭7", "dark, mysterious"),
        [ScaleType.IonianSharp5] = new(ScaleFamily.HarmonicMinorModes, "ionian ♯5", "1 2 3 4 ♯5 6 7", "bright but uneasy"),
        [ScaleType.DorianSharp4] = new(ScaleFamily.HarmonicMinorModes, "dorian ♯4", "1 2 ♭3 ♯4 5 6 ♭7", "gypsy, Eastern European"),
        [ScaleType.PhrygianDominant] = new(ScaleFamily.HarmonicMinorModes, "phrygian dominant", "1 ♭2 3 4 5 ♭6 ♭7", "flamenco, Middle Eastern, neoclassical metal"),
        [ScaleType.LydianSharp2] = new(ScaleFamily.HarmonicMinorModes, "lydian ♯2", "1 ♯2 3 ♯4 5 6 7", "exotic, shimmering"),
        [ScaleType.Ultralocrian] = new(ScaleFamily.HarmonicMinorModes, "ultralocrian", "1 ♭2 ♭3 ♭4 ♭5 ♭6 𝄫7", "very dark, for diminished chords"),

        [ScaleType.MajorPentatonic] = new(ScaleFamily.PentatonicBlues, "major pentatonic", "1 2 3 5 6", "cheerful, country, folk"),
        [ScaleType.MinorPentatonic] = new(ScaleFamily.PentatonicBlues, "minor pentatonic", "1 ♭3 4 5 ♭7", "blues, rock, a bit sad"),
        [ScaleType.DominantPentatonic] = new(ScaleFamily.PentatonicBlues, "dominant pentatonic", "1 2 3 5 ♭7", "bluesy major, over 7 chords"),
        [ScaleType.MinorSixthPentatonic] = new(ScaleFamily.PentatonicBlues, "minor 6 pentatonic", "1 ♭3 4 5 6", "dorian flavour, soulful"),
        [ScaleType.Blues] = new(ScaleFamily.PentatonicBlues, "blues", "1 ♭3 4 ♭5 5 ♭7", "gritty, soulful, bluesy"),
        [ScaleType.MajorBlues] = new(ScaleFamily.PentatonicBlues, "major blues", "1 2 ♭3 3 5 6", "happy blues, country, rock 'n' roll"),

        [ScaleType.WholeTone] = new(ScaleFamily.Symmetric, "whole tone", "1 2 3 ♯4 ♯5 ♭7", "dreamy, weightless, like a dream sequence"),
        [ScaleType.DiminishedHalfWhole] = new(ScaleFamily.Symmetric, "diminished half-whole", "1 ♭2 ♯2 3 ♯4 5 6 ♭7", "tense, for 7♭9 chords"),
        [ScaleType.DiminishedWholeHalf] = new(ScaleFamily.Symmetric, "diminished whole-half", "1 2 ♭3 4 ♭5 ♭6 6 7", "suspenseful, for diminished chords"),
        [ScaleType.Augmented] = new(ScaleFamily.Symmetric, "augmented", "1 ♯2 3 5 ♯5 7", "angular, modern, sci-fi"),

        [ScaleType.BebopMajor] = new(ScaleFamily.Bebop, "bebop major", "1 2 3 4 5 ♯5 6 7", "swinging major lines"),
        [ScaleType.BebopDominant] = new(ScaleFamily.Bebop, "bebop dominant", "1 2 3 4 5 6 ♭7 7", "classic jazz lines over 7 chords"),
        [ScaleType.BebopDorian] = new(ScaleFamily.Bebop, "bebop dorian", "1 2 ♭3 3 4 5 6 ♭7", "swinging minor lines"),

        [ScaleType.HungarianMinor] = new(ScaleFamily.World, "hungarian minor", "1 2 ♭3 ♯4 5 ♭6 7", "dark, gypsy, dramatic"),
        [ScaleType.DoubleHarmonic] = new(ScaleFamily.World, "double harmonic", "1 ♭2 3 4 5 ♭6 7", "Arabic, Byzantine, snake-charmer"),
        [ScaleType.Hirajoshi] = new(ScaleFamily.World, "hirajoshi", "1 2 ♭3 5 ♭6", "Japanese, calm and melancholic"),
        [ScaleType.InSen] = new(ScaleFamily.World, "in-sen", "1 ♭2 4 5 ♭7", "Japanese, sparse and haunting"),
    };

    public static ScaleSpec Spec(this ScaleType t) =>
        Specs.TryGetValue(t, out var spec) ? spec : throw new ArgumentOutOfRangeException(nameof(t));

    /// <summary>Steps from the root in semitones.</summary>
    public static IReadOnlyList<int> Formula(this ScaleType t) => t.Spec().Formula;

    public static string DisplayName(this ScaleType t) => t.Spec().Name;

    public static string Mood(this ScaleType t) => t.Spec().Mood;

    public static ScaleFamily Family(this ScaleType t) => t.Spec().Family;

    public static string DisplayName(this ScaleFamily f) => f switch
    {
        ScaleFamily.MajorModes => "major",
        ScaleFamily.MelodicMinorModes => "melodic minor",
        ScaleFamily.HarmonicMinorModes => "harmonic minor",
        ScaleFamily.PentatonicBlues => "pentatonic & blues",
        ScaleFamily.Symmetric => "symmetric",
        ScaleFamily.Bebop => "bebop",
        ScaleFamily.World => "world",
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };
}
