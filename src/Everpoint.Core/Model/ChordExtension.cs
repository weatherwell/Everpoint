namespace Everpoint.Core.Model;

/// <summary>Notes that can be added on top of a basic chord.</summary>
public enum ChordExtension
{
    Sixth, Seventh, MajorSeventh, Ninth, Eleventh, Thirteenth,
    // altered tensions (mostly on dominant 7 chords)
    FlatNinth, SharpNinth, SharpEleventh, FlatThirteenth,
}

public static class ChordExtensionInfo
{
    /// <summary>Distance from the root in semitones (above the octave for 9, 11, 13).</summary>
    public static int Semitones(this ChordExtension e) => e switch
    {
        ChordExtension.Sixth => 9,
        ChordExtension.Seventh => 10,
        ChordExtension.MajorSeventh => 11,
        ChordExtension.Ninth => 14,
        ChordExtension.Eleventh => 17,
        ChordExtension.Thirteenth => 21,
        ChordExtension.FlatNinth => 13,
        ChordExtension.SharpNinth => 15,
        ChordExtension.SharpEleventh => 18,
        ChordExtension.FlatThirteenth => 20,
        _ => throw new ArgumentOutOfRangeException(nameof(e)),
    };

    public static string Symbol(this ChordExtension e) => e switch
    {
        ChordExtension.Sixth => "6",
        ChordExtension.Seventh => "7",
        ChordExtension.MajorSeventh => "maj7",
        ChordExtension.Ninth => "9",
        ChordExtension.Eleventh => "11",
        ChordExtension.Thirteenth => "13",
        ChordExtension.FlatNinth => "♭9",
        ChordExtension.SharpNinth => "♯9",
        ChordExtension.SharpEleventh => "♯11",
        ChordExtension.FlatThirteenth => "♭13",
        _ => throw new ArgumentOutOfRangeException(nameof(e)),
    };

    /// <summary>Short description of the mood the extension adds.</summary>
    public static string Mood(this ChordExtension e) => e switch
    {
        ChordExtension.Sixth => "6: warm, nostalgic",
        ChordExtension.Seventh => "7: bluesy, wants to move on",
        ChordExtension.MajorSeventh => "maj7: soft, dreamy, jazzy",
        ChordExtension.Ninth => "9: rich, colourful",
        ChordExtension.Eleventh => "11: open, modern, floating",
        ChordExtension.Thirteenth => "13: lush, sophisticated",
        ChordExtension.FlatNinth => "♭9: dark, Spanish tension",
        ChordExtension.SharpNinth => "♯9: the \"Hendrix chord\", gritty and bluesy",
        ChordExtension.SharpEleventh => "♯11: bright, Lydian shimmer",
        ChordExtension.FlatThirteenth => "♭13: dark, bittersweet",
        _ => throw new ArgumentOutOfRangeException(nameof(e)),
    };

    /// <summary>Parses a symbol such as "7", "maj7", "9", "b9", "#11" (case-insensitive; "M7" and "Δ" mean maj7).</summary>
    public static ChordExtension Parse(string symbol)
    {
        var s = (symbol?.Trim() ?? "").Replace('#', '♯');
        if (s.StartsWith('b')) s = "♭" + s[1..];
        if (s is "M7" or "Δ" or "Δ7") return ChordExtension.MajorSeventh;
        foreach (var e in Enum.GetValues<ChordExtension>())
            if (string.Equals(e.Symbol(), s, StringComparison.OrdinalIgnoreCase))
                return e;
        throw new ArgumentException($"Unknown chord extension \"{symbol}\"", nameof(symbol));
    }
}
