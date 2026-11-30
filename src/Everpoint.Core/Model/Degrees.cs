namespace Everpoint.Core.Model;

/// <summary>Scale-degree labels ("1", "♭3", "5" …) by distance from the root in semitones.</summary>
public static class Degrees
{
    private static readonly string[] Labels = ["1", "♭2", "2", "♭3", "3", "4", "♭5", "5", "♭6", "6", "♭7", "7"];

    public static string Label(int semitonesFromRoot) => Labels[NoteNames.Mod12(semitonesFromRoot)];
}
