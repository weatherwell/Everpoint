using Everpoint.Core.Localization;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>Converts between pitch classes (0 = C … 11 = B) and note names.</summary>
public static class NoteNames
{
    private static readonly string[] Sharps = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly Dictionary<char, int> Letters = new()
    {
        ['C'] = 0, ['D'] = 2, ['E'] = 4, ['F'] = 5, ['G'] = 7, ['A'] = 9, ['B'] = 11,
    };

    public static IReadOnlyList<string> All => Sharps;

    public static string ToName(int pitchClass) => Sharps[Mod12(pitchClass)];

    /// <summary>Parses "A", "F#", "Bb", "C♯", "E♭" into a pitch class.</summary>
    public static int Parse(string name)
    {
        var s = name?.Trim() ?? "";
        if (s.Length == 0 || !Letters.TryGetValue(char.ToUpperInvariant(s[0]), out var pc))
            throw new InvalidNoteException(Loc.Format(CoreText.Error_UnknownNote, name));

        foreach (var c in s[1..])
        {
            pc += c switch
            {
                '#' or '♯' => 1,
                'b' or '♭' => -1,
                _ => throw new InvalidNoteException(Loc.Format(CoreText.Error_UnknownNote, name)),
            };
        }
        return Mod12(pc);
    }

    public static bool TryParse(string name, out int pitchClass)
    {
        try { pitchClass = Parse(name); return true; }
        catch (InvalidNoteException) { pitchClass = -1; return false; }
    }

    public static int Mod12(int value) => ((value % 12) + 12) % 12;
}
