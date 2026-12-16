using Everpoint.Core.Localization;
using Everpoint.Core.Model;

namespace Everpoint.Core.Storage;

public enum FeaturedKind { Classical, Traditional, Exercise }

/// <summary>
/// The pieces that come with Everpoint. Only what is free for everyone: melodies whose composers died long ago,
/// traditional tunes and exercises, all written down here for the guitar, not taken from anybody's tab or edition.
/// </summary>
public sealed class FeaturedPiece
{
    private readonly string _tab;
    private Phrase? _phrase;

    internal FeaturedPiece(string key, FeaturedKind kind, int tempo, string meter, string tab) =>
        (Key, Kind, Tempo, Meter, _tab) = (key, kind, tempo, meter, tab);

    /// <summary>Picks the texts: "Featured_{Key}" is the title, "Featured_{Key}_By" the composer or what it is.</summary>
    public string Key { get; }
    public FeaturedKind Kind { get; }
    public int Tempo { get; }
    /// <summary>"4/4", "3/8"…</summary>
    public string Meter { get; }

    public string Title => Loc.Get($"Featured_{Key}");
    public string By => Loc.Get($"Featured_{Key}_By");

    public Phrase Phrase => _phrase ??= FeaturedCatalogue.Read(_tab, Tempo, Meter);

    /// <summary>As something to open; saved from the editor, it becomes the user's own copy.</summary>
    public SavedConstruction ToConstruction() => new(Title, new Phrase(Phrase.Steps, Phrase.Tempo, Phrase.BeatsPerBar, Phrase.Bars, Title)) { Tuning = Tuning.Standard.OpenStringsMidi };
}

public static class FeaturedCatalogue
{
    public static IReadOnlyList<FeaturedPiece> Pieces { get; } =
    [
        new("OdeToJoy", FeaturedKind.Classical, 108, "4/4", """
            q 5.3+1.0 1.0 1.1 1.3 | 6.3+1.3 1.1 1.0 2.3 | 5.3+2.1 2.1 2.3 1.0 | q. 6.3+1.0 e 2.3 h 2.3 |
            q 5.3+1.0 1.0 1.1 1.3 | 6.3+1.3 1.1 1.0 2.3 | 5.3+2.1 2.1 2.3 1.0 | q. 6.3+2.3 e 2.1 h 5.3+2.1 |
            q 6.3+2.3 2.3 1.0 2.1 | 6.3+2.3 e 1.0 1.1 q 1.0 2.1 | 6.3+2.3 e 1.0 1.1 q 1.0 2.3 | 2.1 2.3 h 6.3+3.0 |
            q 5.3+1.0 1.0 1.1 1.3 | 6.3+1.3 1.1 1.0 2.3 | 5.3+2.1 2.1 2.3 1.0 | q. 6.3+2.3 e 2.1 h 5.3+4.2+3.0+2.1
            """),
        new("FurElise", FeaturedKind.Classical, 66, "3/8", """
            s 1.0 2.4 | 1.0 2.4 1.0 2.0 2.3 2.1 | e 5.0+3.2 s r 5.3 4.2 3.2 | e 6.0+2.0 s r 4.2 3.1 2.0 | e 5.0+2.1 s r 4.2 1.0 2.4 |
            1.0 2.4 1.0 2.0 2.3 2.1 | e 5.0+3.2 s r 5.3 4.2 3.2 | e 6.0+2.0 s r 4.2 2.1 2.0 | q. 5.0+3.2
            """),
        new("MinuetInG", FeaturedKind.Classical, 112, "3/4", """
            q 6.3+2.3 e 3.0 3.2 2.0 2.1 | q 6.3+2.3 3.0 3.0 | 5.3+1.0 e 2.1 2.3 1.0 1.2 | q 6.3+1.3 3.0 3.0 |
            q 5.0+2.1 e 2.3 2.1 2.0 3.2 | q 6.3+2.0 e 2.1 2.0 3.2 3.0 | q 4.4 e 3.0 3.2 2.0 3.0 | h. 4.0+3.2 |
            q 6.3+2.3 e 3.0 3.2 2.0 2.1 | q 6.3+2.3 3.0 3.0 | 5.3+1.0 e 2.1 2.3 1.0 1.2 | q 6.3+1.3 3.0 3.0 |
            q 5.0+2.1 e 2.3 2.1 2.0 3.2 | q 6.3+2.0 e 2.1 2.0 3.2 3.0 | q 4.0+3.2 e 2.0 3.2 3.0 4.4 | h. 6.3+3.0
            """),
        new("BourreeEMinor", FeaturedKind.Classical, 120, "4/4", """
            e 1.0 1.2 | q 1.3 e 1.2 1.0 q 2.4 e 1.0 1.2 | q 2.0 e 2.2 2.4 q 1.0 e 2.3 2.1 | q 2.0 e 3.2 3.0 q 4.4 e 3.0 3.2 | 2.0 3.2 3.0 4.4 q 4.2 e 1.0 1.2 |
            q 1.3 e 1.2 1.0 q 2.4 e 1.0 1.2 | q 2.0 e 2.2 2.4 q 1.0 e 2.3 2.1 | q 2.0 e 3.2 3.0 q. 4.4 e 3.0 | h. 3.0
            """),
        new("CanonInD", FeaturedKind.Classical, 76, "4/4", """
            e 4.0 3.2 2.3 1.2 5.0 4.2 3.2 2.2 | 5.2 4.4 3.4 2.3 6.2 4.4 3.2 2.2 | 6.3 4.0 3.0 2.0 4.0 3.2 2.3 1.2 | 6.3 4.0 3.0 2.0 5.0 4.2 3.2 2.2 |
            4.0 3.2 2.3 1.2 5.0 4.2 3.2 2.2 | 5.2 4.4 3.4 2.3 6.2 4.4 3.2 2.2 | 6.3 4.0 3.0 2.0 4.0 3.2 2.3 1.2 | 6.3 4.0 3.0 2.0 5.0 4.2 3.2 2.2 |
            w 4.0+3.2+2.3+1.2
            """),
        new("MountainKing", FeaturedKind.Classical, 126, "4/4", """
            e 5.0 5.2 5.3 4.0 4.2 5.3 q 4.2 | e 4.1 5.2 q 4.1 e 4.0 5.1 q 4.0 | e 5.0 5.2 5.3 4.0 4.2 5.3 4.2 3.2 | 3.0 4.2 5.3 4.2 h 3.0 |
            e 5.0 5.2 5.3 4.0 4.2 5.3 q 4.2 | e 4.1 5.2 q 4.1 e 4.0 5.1 q 4.0 | e 5.0 5.2 5.3 4.0 4.2 5.3 4.2 3.2 | 3.0 4.2 5.3 4.2 h 3.0 |
            e 4.2 4.4 3.1 3.2 2.0 3.1 q 2.0 | e 2.1 3.1 q 2.1 e 2.0 3.1 q 2.0 | e 4.2 4.4 3.1 3.2 2.0 3.1 q 2.0 | e 2.1 3.1 q 2.1 h 2.0
            """),
        new("Greensleeves", FeaturedKind.Traditional, 96, "6/8", """
            e 3.2 | q 5.0+2.1 e 2.3 e. 1.0 s 1.1 e 1.0 | q 6.3+2.3 e 2.0 e. 3.0 s 3.2 e 2.0 | q 5.0+2.1 e 3.2 e. 3.2 s 3.1 e 3.2 | q 6.0+2.0 e 3.1 q 4.2 e 3.2 |
            q 5.0+2.1 e 2.3 e. 1.0 s 1.1 e 1.0 | q 6.3+2.3 e 2.0 e. 3.0 s 3.2 e 2.0 | e. 5.0+2.1 s 2.0 e 3.2 e. 6.0+3.1 s 4.4 e 3.1 | h. 5.0+3.2 |
            q. 5.3+1.3 e. 1.3 s 1.2 e 1.0 | q 6.3+2.3 e 2.0 e. 3.0 s 3.2 e 2.0 | q 5.0+2.1 e 3.2 e. 3.2 s 3.1 e 3.2 | q 6.0+2.0 e 3.1 q. 4.2 |
            q. 5.3+1.3 e. 1.3 s 1.2 e 1.0 | q 6.3+2.3 e 2.0 e. 3.0 s 3.2 e 2.0 | e. 5.0+2.1 s 2.0 e 3.2 e. 6.0+3.1 s 4.4 e 3.1 | h. 5.0+3.2
            """),
        new("AmazingGrace", FeaturedKind.Traditional, 84, "3/4", """
            q 4.0 | h 6.3+3.0 e 2.0 3.0 | h 2.0 q 3.2 | h 5.3+3.0 q 4.2 | h 4.0 q 4.0 | h 6.3+3.0 e 2.0 3.0 | h 2.0 q 3.2 | h. 4.0+2.3 | h r q 2.0 |
            q. 6.3+2.3 e 2.0 q 3.0 | h 4.0 q 4.2 | q. 5.3+3.0 e 3.0 q 4.2 | h 4.0 q 4.0 | h 6.3+3.0 e 2.0 3.0 | h 4.0+2.0 q 3.2 | h. 6.3+3.0
            """),
        new("DrunkenSailor", FeaturedKind.Traditional, 132, "4/4", """
            q 5.0+1.0 e 1.0 1.0 q 1.0 e 1.0 1.0 | q 5.0+1.0 3.2 2.1 1.0 | 6.3+2.3 e 2.3 2.3 q 2.3 e 2.3 2.3 | q 6.3+2.3 3.0 2.0 2.3 |
            q 5.0+1.0 e 1.0 1.0 q 1.0 e 1.0 1.0 | q 5.0+1.0 1.2 1.3 1.5 | 6.3+1.3 1.0 2.3 2.0 | h 5.0+3.2 5.0+4.2+3.2
            """),
        new("Sakura", FeaturedKind.Traditional, 80, "4/4", """
            q 3.2 3.2 h 2.0 | q 3.2 3.2 h 2.0 | q 3.2 2.0 2.1 2.0 | 3.2 e 2.0 3.2 h 4.3 |
            q 4.2 5.3 4.2 4.3 | 4.2 e 4.2 5.3 h 5.2 | q 3.2 2.0 2.1 2.0 | 3.2 e 2.0 3.2 h 4.3 |
            q 4.2 5.3 4.2 4.3 | 4.2 e 4.2 5.3 h 5.2 | q 3.2 3.2 h 2.0 | q 3.2 3.2 h 2.0 | q 4.2 4.3 e 2.0 3.2 q 4.3 | w 6.0+4.2
            """),
        new("Spider", FeaturedKind.Exercise, 80, "4/4", """
            e 6.1 6.2 6.3 6.4 5.1 5.2 5.3 5.4 | 4.1 4.2 4.3 4.4 3.1 3.2 3.3 3.4 | 2.1 2.2 2.3 2.4 1.1 1.2 1.3 1.4 |
            1.4 1.3 1.2 1.1 2.4 2.3 2.2 2.1 | 3.4 3.3 3.2 3.1 4.4 4.3 4.2 4.1 | 5.4 5.3 5.2 5.1 6.4 6.3 6.2 6.1
            """),
        new("PentatonicTriplets", FeaturedKind.Exercise, 90, "4/4", """
            et 6.5 6.8 5.5 5.7 4.5 4.7 3.5 3.7 2.5 2.8 1.5 1.8 | 1.8 1.5 2.8 2.5 3.7 3.5 4.7 4.5 5.7 5.5 6.8 6.5 |
            6.5 6.8 5.5 6.8 5.5 5.7 5.5 5.7 4.5 5.7 4.5 4.7 | 4.5 4.7 3.5 4.7 3.5 3.7 3.5 3.7 2.5 3.7 2.5 2.8 | 2.5 2.8 1.5 2.8 1.5 1.8 h 1.5
            """),
        new("ThreePerString", FeaturedKind.Exercise, 84, "4/4", """
            et 6.5 6.7 6.8 5.5 5.7 5.8 4.5 4.7 4.9 3.5 3.7 3.9 | 2.6 2.8 2.10 1.7 1.8 1.10 1.10 1.8 1.7 2.10 2.8 2.6 | 3.9 3.7 3.5 4.9 4.7 4.5 5.8 5.7 5.5 6.8 6.7 6.5 | w 6.5
            """),
        new("Fingerpicking", FeaturedKind.Exercise, 92, "4/4", """
            e 5.3 2.1 4.2 3.0 5.3 2.1 4.2 3.0 | 5.0 2.1 4.2 3.2 5.0 2.1 4.2 3.2 | 4.3 1.0 3.2 2.1 4.3 1.0 3.2 2.1 | 6.3 2.0 4.0 3.0 6.3 2.0 4.0 3.0 |
            5.3 2.1 4.2 3.0 5.3 2.1 4.2 3.0 | 5.0 2.1 4.2 3.2 5.0 2.1 4.2 3.2 | 4.3 1.0 3.2 2.1 6.3 2.0 4.0 3.0 | w 5.3+4.2+3.0+2.1+1.0
            """),
        new("BluesShuffle", FeaturedKind.Exercise, 104, "4/4", Shuffle("A A A A D D A A E D A E") + " | w 5.0+4.2+3.2"),
        new("Gallop", FeaturedKind.Exercise, 110, "4/4", """
            e 6.0m s 6.0m 6.0m e 6.0m s 6.0m 6.0m q 6.3+5.5 6.5+5.7 | e 6.0m s 6.0m 6.0m e 6.0m s 6.0m 6.0m q 6.7+5.9 e 6.5+5.7 6.3+5.5 |
            e 6.0m s 6.0m 6.0m e 6.0m s 6.0m 6.0m q 6.3+5.5 6.5+5.7 | e 6.0m s 6.0m 6.0m e 6.0m s 6.0m 6.0m q 6.8+5.10 6.7+5.9 |
            w 6.0+5.2+4.2
            """),
    ];

    /// <summary>A bar of the old boogie figure for each chord: root and fifth, then root and sixth, long and short.</summary>
    private static string Shuffle(string chords) => string.Join(" | ", chords.Split(' ').Select(c =>
    {
        var (root, next) = c switch { "A" => ("5.0", 4), "D" => ("4.0", 3), _ => ("6.0", 5) };
        var (fifth, sixth) = ($"{root}+{next}.2", $"{root}+{next}.4");
        return string.Join(" ", new[] { fifth, sixth, fifth, sixth }.Select(g => $"qt {g} et {g}"));
    }));

    /// <summary>
    /// Reads the short notation above: bars between "|"; a duration (w h q e s, with "." or "t" for a triplet) holds
    /// until the next one; notes are string.fret with the strings counted as guitarists do (1 = thinnest), joined by
    /// "+" when they sound together, "m" = palm mute; "r" is a rest. A shorter first bar is an upbeat.
    /// </summary>
    internal static Phrase Read(string tab, int tempo, string meter)
    {
        var signature = meter.Split('/').Select(int.Parse).ToArray();
        var full = new PhraseBar(signature[0], signature[1]);
        var open = Tuning.Standard.OpenStringsMidi;
        var steps = new List<PhraseStep>();
        var bars = new List<PhraseBar>();
        var duration = NoteDuration.Quarter;
        foreach (var bar in tab.Split('|'))
        {
            NoteDuration? length = null;
            foreach (var token in bar.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if ("whqes".Contains(token[0]))
                {
                    duration = new NoteDuration(1, 1 << "whqes".IndexOf(token[0]));
                    if (token.EndsWith('.')) duration = duration.Dotted();
                    if (token.EndsWith('t')) duration = duration.Triplet();
                    continue;
                }
                steps.Add(new PhraseStep(duration, token == "r" ? [] : [.. token.Split('+').Select(NoteOf).OrderBy(n => n.StringIndex)]));
                length = length is { } before ? before + duration : duration;
            }
            if (length is not { } whole) throw new FormatException("An empty bar");
            var isUpbeat = bars.Count == 0 && whole.Value < full.Length;
            if (!isUpbeat && Math.Abs(whole.Value - full.Length) > 1e-9 && bars.Count < tab.Count(c => c == '|'))
                throw new FormatException($"Bar {bars.Count + 1} is {whole} long, not {full}");
            bars.Add(Math.Abs(whole.Value - full.Length) < 1e-9 ? full : new PhraseBar(whole.Numerator, whole.Denominator));
        }
        // a plain 4/4 or 3/4 piece is a phrase like any the user writes
        var regular = signature[1] == 4 && bars.All(b => b == full);
        return new Phrase(steps, tempo, Math.Max(2, (int)(full.Length * 4)), regular ? null : bars);

        VoicingNote NoteOf(string text)
        {
            var muted = text.EndsWith('m');
            var parts = text.TrimEnd('m').Split('.');
            var (index, fret) = (6 - int.Parse(parts[0]), int.Parse(parts[1]));
            return new VoicingNote(index, fret, open[index] + fret, muted ? new NoteStyle(PalmMute: true) : null);
        }
    }
}
