namespace Everpoint.Core.Model;

/// <summary>Open-string notes as MIDI numbers, from the lowest (thickest) string to the highest.</summary>
public sealed class Tuning
{
    public Tuning(string name, params int[] openStringsMidi)
    {
        if (openStringsMidi.Length == 0)
            throw new ArgumentException("A tuning needs at least one string", nameof(openStringsMidi));
        Name = name;
        OpenStringsMidi = openStringsMidi;
    }

    /// <summary>E A D G B E.</summary>
    public static Tuning Standard { get; } = new("Standard", 40, 45, 50, 55, 59, 64);

    public string Name { get; }

    public IReadOnlyList<int> OpenStringsMidi { get; }

    public int StringCount => OpenStringsMidi.Count;
}
