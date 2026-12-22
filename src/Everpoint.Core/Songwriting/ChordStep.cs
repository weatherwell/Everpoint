using Everpoint.Core.Model;

namespace Everpoint.Core.Songwriting;

/// <summary>
/// One chord of a progression, as a Roman numeral: how far its root is from the tonic, and whether it is minor.
/// Numerals count from the major scale ("bVI" is a minor key's sixth); upper case is major, lower case minor,
/// "°" diminished.
/// </summary>
public sealed record ChordStep(int Semitones, bool Minor, bool Diminished = false)
{
    private static readonly string[] Numerals = ["I", "II", "III", "IV", "V", "VI", "VII"];
    private static readonly int[] MajorSteps = [0, 2, 4, 5, 7, 9, 11];

    public static ChordStep Tonic(bool minor) => new(0, minor);

    public bool IsTonic => Semitones == 0;

    /// <summary>"bVI", "iv", "vii°", "#IV".</summary>
    public static ChordStep Parse(string text)
    {
        var s = text.Trim();
        var shift = 0;
        while (s.Length > 0 && s[0] is 'b' or '♭' or '#' or '♯') { shift += s[0] is 'b' or '♭' ? -1 : 1; s = s[1..]; }
        var dim = s.EndsWith('°') || s.EndsWith('o');
        if (dim) s = s[..^1];
        var index = Array.IndexOf(Numerals, s.ToUpperInvariant());
        if (index < 0) throw new FormatException($"Not a Roman numeral: \"{text}\"");
        var minor = s != s.ToUpperInvariant();
        return new ChordStep(NoteNames.Mod12(MajorSteps[index] + shift), minor || dim, dim);
    }

    public static IReadOnlyList<ChordStep> ParseAll(string progression) =>
        progression.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToList();

    /// <summary>The chord's tones as pitch classes from a tonic: root, third, fifth.</summary>
    public IReadOnlyList<int> PitchClasses(int tonicPc)
    {
        var root = NoteNames.Mod12(tonicPc + Semitones);
        return [root, NoteNames.Mod12(root + (Minor ? 3 : 4)), NoteNames.Mod12(root + (Diminished ? 6 : 7))];
    }

    /// <summary>The numeral as it is read in a mode: in a minor key its own sixth is "VI", not "bVI".</summary>
    public string Label(ScaleType mode)
    {
        var formula = mode.Formula();
        var degree = -1;
        for (var d = 0; d < formula.Count && d < 7; d++)
            if (NoteNames.Mod12(formula[d]) == Semitones) degree = d;
        string numeral;
        if (degree >= 0) numeral = Numerals[degree];
        else
        {
            // not in the mode: the nearest degree with a sign (♭ below it)
            var d = Array.FindIndex(MajorSteps, m => m == Semitones + 1);
            numeral = d >= 0 ? "♭" + Numerals[d] : "♯" + Numerals[Array.FindIndex(MajorSteps, m => m == Semitones - 1)];
        }
        if (Minor) numeral = numeral.ToLowerInvariant();
        return Diminished ? numeral + "°" : numeral;
    }

    public static string Label(IEnumerable<ChordStep> chords, ScaleType mode) => string.Join(" – ", chords.Select(c => c.Label(mode)));
}
