using Everpoint.Core.Localization;
namespace Everpoint.Core.Model;

/// <summary>Open-string notes as MIDI numbers, from the lowest (thickest) string to the highest.</summary>
public sealed class Tuning
{
    public Tuning(string name, params int[] openStringsMidi)
    {
        if (openStringsMidi.Length == 0)
            throw new ArgumentException("A tuning needs at least one string", nameof(openStringsMidi));
        _name = name;
        OpenStringsMidi = openStringsMidi;
    }

    /// <summary>A preset whose name is translated: read in the current language every time, not when first created.</summary>
    private static Tuning Named(string resourceKey, params int[] openStringsMidi) =>
        new(resourceKey, openStringsMidi) { _nameKey = resourceKey };

    private readonly string _name;
    private string? _nameKey;

    /// <summary>E A D G B E.</summary>
    public static Tuning Standard { get; } = Named(nameof(CoreText.Tuning_Standard), 40, 45, 50, 55, 59, 64);

    /// <summary>Common six-string tunings.</summary>
    public static IReadOnlyList<Tuning> Presets { get; } =
    [
        Standard,
        new("Drop D", 38, 45, 50, 55, 59, 64),
        Named(nameof(CoreText.Tuning_EbStandard), 39, 44, 49, 54, 58, 63),
        Named(nameof(CoreText.Tuning_DStandard), 38, 43, 48, 53, 57, 62),
        new("Drop C", 36, 43, 48, 53, 57, 62),
        new("Open G", 38, 43, 50, 55, 59, 62),
        new("Open D", 38, 45, 50, 54, 57, 62),
        new("DADGAD", 38, 45, 50, 55, 57, 62),
    ];

    /// <summary>
    /// A custom tuning as "each string N semitones up or down from standard" — this way the octave is never
    /// in question (a string tuned down to D is the D just below E, not some other D).
    /// </summary>
    public static Tuning FromOffsets(IReadOnlyList<int> semitonesFromStandard)
    {
        if (semitonesFromStandard.Count != Standard.StringCount)
            throw new ArgumentException("One offset per string", nameof(semitonesFromStandard));
        if (semitonesFromStandard.Any(o => o is < -12 or > 7))
            throw new ArgumentOutOfRangeException(nameof(semitonesFromStandard), "A string can go at most an octave down or a fifth up");
        var midi = Standard.OpenStringsMidi.Zip(semitonesFromStandard, (m, o) => m + o).ToArray();
        return Presets.FirstOrDefault(p => p.OpenStringsMidi.SequenceEqual(midi)) ?? Named(nameof(CoreText.Tuning_Custom), midi);
    }

    public string Name => _nameKey is null ? _name : Loc.Get(_nameKey);

    public IReadOnlyList<int> OpenStringsMidi { get; }

    public int StringCount => OpenStringsMidi.Count;

    /// <summary>"D A D G B E" — note names from the lowest string.</summary>
    public string Notes => string.Join(" ", OpenStringsMidi.Select(m => NoteNames.ToName(m % 12)));

    /// <summary>Semitones from standard per string (for the custom editor).</summary>
    public IReadOnlyList<int> OffsetsFromStandard =>
        OpenStringsMidi.Zip(Standard.OpenStringsMidi, (m, s) => m - s).ToList();

    public bool SameAs(Tuning other) => OpenStringsMidi.SequenceEqual(other.OpenStringsMidi);

    public override string ToString() => $"{Name} ({Notes})";
}
