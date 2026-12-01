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
