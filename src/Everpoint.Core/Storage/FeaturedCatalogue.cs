using Everpoint.Core.Localization;
using Everpoint.Core.Model;

namespace Everpoint.Core.Storage;

public enum FeaturedKind { Modern, Classical, Traditional, Exercise }

/// <summary>
/// The pieces that come with Everpoint. Only what is free for everyone: melodies whose composers died long ago,
/// traditional tunes, exercises and pieces of our own, all written down here for the guitar, not taken from anybody's tab or edition.
/// </summary>
public sealed class FeaturedPiece
{
    private readonly string _tab;
    private Phrase? _phrase;

    internal FeaturedPiece(string key, FeaturedKind kind, int tempo, string meter, string tab, string? tone = null) =>
        (Key, Kind, Tempo, Meter, _tab, Tone) = (key, kind, tempo, meter, tab, tone);

    /// <summary>The tone it is written for (<see cref="Sound.Instrument.Id"/>); null = whatever the user plays with.</summary>
    public string? Tone { get; }

    /// <summary>Picks the texts: "Featured_{Key}" is the title, "Featured_{Key}_By" the composer or what it is.</summary>
    public string Key { get; }
    public FeaturedKind Kind { get; }
    public int Tempo { get; }
    /// <summary>"4/4", "3/8"…</summary>
    public string Meter { get; }

    public string Title => Loc.Get($"Featured_{Key}");
    public string By => Loc.Get($"Featured_{Key}_By");

    /// <summary>Written in the catalogue's own notation, or (starting with "#p=") a link as Share makes it.</summary>
    public Phrase Phrase => _phrase ??= _tab.StartsWith(Export.PhraseLink.Prefix, StringComparison.Ordinal)
        ? Export.PhraseLink.Read(_tab)!.Phrase
        : FeaturedCatalogue.Read(_tab, Tempo, Meter);

    /// <summary>As something to open; saved from the editor, it becomes the user's own copy.</summary>
    public SavedConstruction ToConstruction() => new(Title, new Phrase(Phrase.Steps, Phrase.Tempo, Phrase.BeatsPerBar, Phrase.Bars, Title)) { Tuning = Tuning.Standard.OpenStringsMidi, Tone = Tone };
}

public static class FeaturedCatalogue
{
    /// <summary>What the app opens with: the fast runs on a distorted guitar, the neck lit up all over at the first ▶.</summary>
    public static FeaturedPiece Start => Pieces.First(p => p.Key == "ScaleRuns");

    /// <summary>The thrash riff taken apart in Technique (Riff breakdowns), as Share writes it.</summary>
    public const string ThrashRiff = "#p=AWPT0DUyt3YQcsksLskvKsnMz3PNSU0uKcpMZjjByMLAxMjByMIk8IMByGQAEnYMDQ0NDKgISjE6MDpgl2VggBFsbIyMEMQMRkh8IECXBSIgZmaGE6ys7AwMbBwMDCAaxkYXZWVn42DjwKUWZA8rCLECFYAQmGBkZIIDGBtZDAYA";

    public static IReadOnlyList<FeaturedPiece> Pieces { get; } =
    [
        // picked chords, the same chords strummed, a last one to ring out
        new("OpenRoad", FeaturedKind.Modern, 88, "4/4", $"""
            *
            [C] e 5.3+1.0 3.0 2.1 3.0 4.2 3.0 2.1 3.0 | [G/B] 5.2+2.3 3.0 4.0 3.0 2.3 3.0 4.0 3.0 |
            [Am7] 5.0+2.1 3.0 4.2 3.0 1.0 2.1 3.0 4.2 | [Fmaj7] 4.3+2.1 3.2 1.0 2.1 3.2 1.0 2.1 3.2 |
            [C/E] 6.0+2.1 3.0 4.2 3.0 1.0 2.1 3.0 4.2 | [Dm7] 4.0+1.1 3.2 2.1 3.2 1.1 2.1 3.2 2.1 |
            [Gsus4] 6.3+2.1 4.0 3.0 2.1 1.3 2.1 3.0 4.0 | [G] 6.3+2.0 4.0 3.0 2.0 1.3 2.0 3.0 4.0 |
            [C] {Strummed("5.3+4.2+3.0+2.1+1.0")} | [G/B] {Strummed("5.2+4.0+3.0+2.3+1.3")} |
            [Am7] {Strummed("5.0+4.2+3.0+2.1+1.0")} | [Fmaj7] {Strummed("4.3+3.2+2.1+1.0")} |
            [C/E] {Strummed("6.0+5.3+4.2+3.0+2.1+1.0")} | [Dm7] {Strummed("4.0+3.2+2.1+1.1")} |
            [Gsus4] {Strummed("6.3+4.0+3.0+2.1+1.3")} | [G] {Strummed("6.3+5.2+4.0+3.0+2.3+1.3")} |
            [Cadd9] e 5.3 4.2 3.0 2.3 h 1.3 | w 5.3+4.2+3.0+2.3+1.3
            """, "SteelAcoustic"),
        // three notes on a string, a position higher with every run; then small turns down the two thin strings
        // the riff of Technique's breakdown: fifths, gallops and a chromatic run at 200 BPM
        new("ThrashRiff", FeaturedKind.Modern, 200, "4/4", ThrashRiff, "DistortionElectric"),
        new("ScaleRuns", FeaturedKind.Modern, 112, "4/4", $"""
            st {Bars(24, [.. Run(3), .. Run(5).Reverse(), .. Run(7), .. Run(8).Reverse(), .. Run(10), .. Run(12).Reverse(), .. Run(13).Take(12)])} |
            {Turns("2.17 1.13 1.15 1.17", "2.15 1.12 1.13 1.15")} | {Turns("2.13 1.10 1.12 1.13", "2.12 1.8 1.10 1.12")} |
            {Turns("2.10 1.7 1.8 1.10", "2.8 1.5 1.7 1.8")} |
            {Bars(24, [.. Run(5), "1.12", "1.13", "1.15", "1.12", "1.13", "1.15"])} | w 1.17v
            """, "DistortionElectric"),
        // ninth chords struck and choked in sixteenths, a low answer, the chords slipping down to the start again
        new("FunkInE", FeaturedKind.Modern, 100, "4/4", Funk(), "CleanElectric"),
        // ii–V–I–VI: the chords alone, then a swinging line through them
        new("JazzInC", FeaturedKind.Modern, 126, "4/4", """
            [Dm9] q 5.5+4.3+3.5+2.5 qt r et 5.5+4.3+3.5+2.5 h r | [G13] q 6.3+4.3+3.4+2.5 qt r et 6.3+4.3+3.4+2.5 h r |
            [Cmaj9] q 5.3+4.2+3.4+2.3 qt r et 5.3+4.2+3.4+2.3 h r | [A7♭13] q 6.5+4.5+3.6+2.6 qt r et 6.5+4.5+3.6+2.6 h r |
            [Dm9] qt 5.5 et 5.8 qt 4.7 et 3.5 qt 2.5 et 3.7 qt 3.5 et 4.7 | [G7♭9] qt 3.4 et 3.7 qt 2.6 et 1.4 qt 2.8 et 2.6 qt 3.7 et 3.4 |
            [Cmaj7] qt 3.5 et 2.5 qt 2.8 et 1.7 qt 1.5 et 2.8 qt 2.5 et 3.5 | [A7♭9] qt 3.6 et 2.5 qt 2.8 et 1.6 qt 1.5 et 2.8 qt 2.6 et 2.5 |
            [Dm9] qt 2.6 et 2.5 qt 3.7 et 3.5 qt 4.7 et 3.5 qt 3.7 et 2.6 | [G7♭9] qt 2.5 et 2.4 qt 3.7 et 3.4 qt 4.6 et 5.8 qt 5.5 et 6.7 |
            [C6/9] w 5.3+4.2+3.2+2.3+1.3
            """, "CleanElectric"),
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

    /// <summary>Down, down, up, up, down, up: the strum every beginner starts with. Going up the pick catches only the thin strings.</summary>
    private static string Strummed(string chord)
    {
        var up = "^" + string.Join('+', chord.Split('+')[^3..]);
        return $"q {chord} e {chord} q {up} e {up} {chord} {up}";
    }

    /// <summary>A natural minor, three notes on each string, from the first of its notes at or above a fret of the thickest one.</summary>
    private static IEnumerable<string> Run(int fret)
    {
        var midi = Tuning.Standard.OpenStringsMidi[0] + fret;
        foreach (var text in Enumerable.Range(0, 18))
        {
            while (!new[] { 0, 2, 4, 5, 7, 9, 11 }.Contains(midi % 12)) midi++; // the notes of A minor are the white keys
            yield return $"{6 - text / 3}.{midi - Tuning.Standard.OpenStringsMidi[text / 3]}";
            midi++;
        }
    }

    private static string Bars(int notes, IEnumerable<string> all) => string.Join(" | ", all.Chunk(notes).Select(b => string.Join(' ', b)));

    /// <summary>Six notes round and round: one on the lower string, then up and down three on the higher one. Each shape twice.</summary>
    private static string Turns(params string[] shapes) => string.Join(' ', shapes.SelectMany(s =>
    {
        var n = s.Split(' ');
        string[] turn = [n[0], n[1], n[2], n[3], n[2], n[1]];
        return turn.Concat(turn);
    }));

    private static string Funk()
    {
        const string x = "3.7x+2.7x+1.7x";
        static string Ninth(int up) => $"5.{7 + up}+4.{6 + up}+3.{7 + up}+2.{7 + up}";
        const string a13 = "4.5+3.6+2.7+1.5";
        static string Groove(string c) => $"s {c} {x} {x} {c} {x} {x} {c} {x} r {c} {x} {x} {c} {c} {x} {x}";
        const string answer = "s 5.7 r 5.7x 4.7 r 4.9 3.7 r 3.9 3.7h 4.9 4.7 4.5 4.7x 5.7 r";
        var slip = $"s {Ninth(3)} {x} {x} {Ninth(3)} {x} {x} {Ninth(2)} {x} {x} {Ninth(2)} {x} {x} {Ninth(1)} {x} {Ninth(1)} {x}";
        return $"[E9] {Groove(Ninth(0))} | {answer} | {Groove(Ninth(0))} | {answer} | [A13] {Groove(a13)} | {Groove(a13)} | "
               + $"[E9] {Groove(Ninth(0))} | {answer} | [G9 – F♯9 – F9] {slip} | [E9] q. {Ninth(0)} e r h {Ninth(0)}";
    }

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
    /// "+" when they sound together, with "m" = palm mute, "x" = dead, "h" = hammered on or pulled off, "v" = vibrato;
    /// "^" before them = struck upwards; "r" is a rest. "*" at the beginning: everything rings on. "[Am]" names the bar.
    /// A shorter first bar is an upbeat.
    /// </summary>
    internal static Phrase Read(string tab, int tempo, string meter)
    {
        var signature = meter.Split('/').Select(int.Parse).ToArray();
        var full = new PhraseBar(signature[0], signature[1]);
        var open = Tuning.Standard.OpenStringsMidi;
        var steps = new List<PhraseStep>();
        var bars = new List<PhraseBar>();
        var duration = NoteDuration.Quarter;
        var ringing = tab.TrimStart().StartsWith('*');
        foreach (var written in tab.Replace("*", "").Split('|'))
        {
            NoteDuration? length = null;
            var (bar, name) = (written.Trim(), (string?)null);
            if (bar.StartsWith('['))
            {
                var end = bar.IndexOf(']');
                (name, bar) = (bar[1..end], bar[(end + 1)..]);
            }
            foreach (var token in bar.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if ("whqes".Contains(token[0]))
                {
                    duration = new NoteDuration(1, 1 << "whqes".IndexOf(token[0]));
                    if (token.EndsWith('.')) duration = duration.Dotted();
                    if (token.EndsWith('t')) duration = duration.Triplet();
                    continue;
                }
                steps.Add(new PhraseStep(duration, []) { Upstroke = token[0] == '^' }
                    .WithNotes(token == "r" ? [] : [.. token.TrimStart('^').Split('+').Select(NoteOf).OrderBy(n => n.StringIndex)]));
                length = length is { } before ? before + duration : duration;
            }
            if (length is not { } whole) throw new FormatException("An empty bar");
            var isUpbeat = bars.Count == 0 && whole.Value < full.Length;
            if (!isUpbeat && Math.Abs(whole.Value - full.Length) > 1e-9 && bars.Count < tab.Count(c => c == '|'))
                throw new FormatException($"Bar {bars.Count + 1} is {whole} long, not {full}");
            bars.Add(Math.Abs(whole.Value - full.Length) < 1e-9 ? full with { Section = name } : new PhraseBar(whole.Numerator, whole.Denominator, name));
        }
        // a plain 4/4 or 3/4 piece is a phrase like any the user writes
        var regular = signature[1] == 4 && bars.All(b => b == full);
        return new Phrase(steps, tempo, Math.Max(2, (int)(full.Length * 4)), regular ? null : bars);

        VoicingNote NoteOf(string text)
        {
            var how = string.Concat(text.Where(char.IsLetter));
            var parts = text[..^how.Length].Split('.');
            var (index, fret) = (6 - int.Parse(parts[0]), int.Parse(parts[1]));
            return new VoicingNote(index, fret, open[index] + fret, 
                how is "" or "v" && !ringing ? null : new NoteStyle(LetRing: ringing, PalmMute: how == "m", Dead: how == "x", Legato: how == "h"),
                how == "v" ? new Articulation(Vibrato: true) : null);
        }
    }
}
