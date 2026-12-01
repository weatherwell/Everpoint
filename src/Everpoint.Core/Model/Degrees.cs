namespace Everpoint.Core.Model;

/// <summary>Scale-degree labels ("1", "♭3", "5" …) by distance from the root in semitones.</summary>
/// <summary>What a note does in a construction; used to colour the dots.</summary>
public enum DegreeRole { Root, Third, Fifth, Seventh, Other }

public static class Degrees
{
    private static readonly string[] Labels = ["1", "♭2", "2", "♭3", "3", "4", "♭5", "5", "♭6", "6", "♭7", "7"];

    public static string Label(int semitonesFromRoot) => Labels[NoteNames.Mod12(semitonesFromRoot)];

    /// <summary>
    /// Scale-degree number 1…7 of a note: ♭2/2 → 2, ♭3/3 → 3, 4 → 4, ♭5/5 → 5, ♭6/6 → 6, ♭7/7 → 7
    /// (9, 11, 13 are 2, 4, 6 an octave up). Used to colour the dots, one colour per degree.
    /// </summary>
    public static int Number(int semitonesFromRoot) => NoteNames.Mod12(semitonesFromRoot) switch
    {
        0 => 1,
        1 or 2 => 2,
        3 or 4 => 3,
        5 => 4,
        6 or 7 => 5,
        8 or 9 => 6,
        _ => 7,
    };

    private static readonly int[] MajorSteps = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>
    /// Semitones above the root of a written degree: "♭3" → 3, "♯4" → 6, "𝄫7" → 9, "9" → 14, "♯11" → 18.
    /// Accidentals: ♭ / b lowers, ♯ / # raises, 𝄫 lowers twice, ♮ changes nothing.
    /// </summary>
    public static int Semitones(string degree)
    {
        var (shift, number) = Parse(degree);
        return MajorSteps[(number - 1) % 7] + 12 * ((number - 1) / 7) + shift;
    }

    /// <summary>
    /// Degree number 1…7 of a written degree, used for the dot colour: "♯4" is a 4 (not a 5 like ♭5),
    /// "♯2" is a 2, "9" is a 2, "13" is a 6. Falls back to the semitone rule for labels that aren't degrees.
    /// </summary>
    public static int Number(string degree, int semitonesFromRoot)
    {
        try { return (Parse(degree).Number - 1) % 7 + 1; }
        catch (FormatException) { return Number(semitonesFromRoot); }
    }

    private static (int Shift, int Number) Parse(string degree)
    {
        var shift = 0;
        var i = 0;
        var text = degree.Trim();
        while (i < text.Length && !char.IsDigit(text[i]))
        {
            if (text.AsSpan(i).StartsWith("𝄫")) { shift -= 2; i += "𝄫".Length; continue; }
            shift += text[i] switch
            {
                '♭' or 'b' => -1,
                '♯' or '#' => 1,
                '♮' => 0,
                _ => throw new FormatException($"Not a degree: \"{degree}\""),
            };
            i++;
        }
        if (!int.TryParse(text.AsSpan(i), out var number) || number < 1)
            throw new FormatException($"Not a degree: \"{degree}\"");
        return (shift, number);
    }

    /// <summary>Root, third (♭3/3), fifth (♭5/5), seventh (♭7/7) or anything else (2, 4, 6, extensions).</summary>
    public static DegreeRole Role(int semitonesFromRoot) => NoteNames.Mod12(semitonesFromRoot) switch
    {
        0 => DegreeRole.Root,
        3 or 4 => DegreeRole.Third,
        6 or 7 => DegreeRole.Fifth,
        10 or 11 => DegreeRole.Seventh,
        _ => DegreeRole.Other,
    };
}
