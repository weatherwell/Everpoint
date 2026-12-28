using Everpoint.Core.Localization;
using Everpoint.Core.Model;

namespace Everpoint.Core.Songwriting;

/// <summary>The parts of a song, in the order they usually come.</summary>
/// <remarks>A pre-chorus climbs from the verse into the chorus; a breakdown strips the band down before the last chorus;
/// an interlude is a short instrumental break between sections, played like the intro. (The interlude came last: the
/// numbers of the others seed the riffs, so they stay.)</remarks>
public enum SongSectionKind { Intro, Verse, PreChorus, Chorus, Bridge, Breakdown, Outro, Interlude }

/// <summary>
/// How the guitar plays the chords of a section: the "vertical" side of the harmony.
/// Every texture fills exactly one 4/4 bar per chord.
/// </summary>
public enum Texture
{
    /// <summary>Palm-muted eighths on the key's lowest note, the chord struck on top of them (metal verse).</summary>
    Pedal,
    /// <summary>Eighth and two sixteenths, palm-muted, on the chord's root (heavy metal).</summary>
    Gallop,
    /// <summary>A riff: power chords, chugs and notes of the scale above the root, one pattern per section.</summary>
    Riff,
    /// <summary>Open power chords that ring (chorus).</summary>
    PowerChords,
    /// <summary>Palm-muted power chords in eighths (rock verse).</summary>
    ChuggedChords,
    /// <summary>An open chord strummed down and up (acoustic).</summary>
    Strum,
    /// <summary>An open chord picked string by string (acoustic).</summary>
    Picking,
    /// <summary>A held chord: struck once and left to sound for the whole bar, nothing else (an ending).</summary>
    Ring,
}

/// <summary>
/// A mood of a style: what it sounds like (the name and a hint) and the chords of its verse and its chorus.
/// The verse ends away from the tonic (tension), the chorus comes home to it (release).
/// </summary>
/// <param name="Key">Names its texts: "Mood_Heroic", "MoodInfo_Heroic".</param>
/// <param name="Verse">Roman numerals from the major scale of the key: "i bVI bVII bVII".</param>
public sealed record SongMood(string Key, string Verse, string Chorus)
{
    public string Name => Loc.Get("Mood_" + Key);
    public string Hint => Loc.Get("MoodInfo_" + Key);

    public IReadOnlyList<ChordStep> VerseChords => ChordStep.ParseAll(Verse);
    public IReadOnlyList<ChordStep> ChorusChords => ChordStep.ParseAll(Chorus);

    /// <summary>"i – VI – VII – VII", the way it is read in its own mode (no flats in a minor key).</summary>
    public string VerseLabel(ScaleType mode) => ChordStep.Label(VerseChords, mode);
    public string ChorusLabel(ScaleType mode) => ChordStep.Label(ChorusChords, mode);
}

/// <summary>
/// A style of song: it chooses the tone, the tuning, the key and the tempo by itself, offers a few moods,
/// and for every section the textures that fit it (the first one is the default).
/// </summary>
/// <param name="Key">Names its texts: "Style_HeavyMetal", "StyleInfo_HeavyMetal".</param>
/// <param name="ToneId">The <see cref="Sound.Instrument.Id"/> it sounds with.</param>
/// <param name="TonicMidi">The key's lowest tonic, at best an open string.</param>
/// <param name="Mode">The scale of the key: riffs take their notes from it.</param>
public sealed record SongStyle(string Key, string Genre, string ToneId, Tuning Tuning, int TonicMidi, ScaleType Mode, int Tempo,
    IReadOnlyList<SongMood> Moods, IReadOnlyDictionary<SongSectionKind, Texture[]> Textures, bool OpenChords = false)
{
    public string Name => Loc.Get("Style_" + Key);
    public string Hint => Loc.Get("StyleInfo_" + Key);
    public string GenreName => Loc.Get("Genre_" + Genre);
    public string GenreHint => Loc.Get("GenreInfo_" + Genre);

    public IReadOnlyList<Texture> TexturesFor(SongSectionKind kind) => Textures[kind];

    /// <summary>
    /// The keys it can be written in, as their lowest tonic: the style's own first. Never below the lowest open string,
    /// and for open chords only the keys whose chords lie well at the nut.
    /// </summary>
    public IReadOnlyList<int> Keys => Key switch
    {
        "HeavyMetal" => [40, 42, 43, 45, 47],
        "HeavierMetal" => [38, 40, 41, 43],
        "Rock" => [40, 42, 43, 45, 47, 48],
        _ => OpenChords ? [43, 48, 50, 45, 40] : [TonicMidi],
    };

    /// <summary>"E", "F♯m": the name of a key (minor where the scale's third is minor).</summary>
    public string KeyName(int tonicMidi) =>
        NoteNames.ToName(tonicMidi) + (Mode.Formula() is { Count: > 2 } f && f[2] == 3 ? "m" : "");

    /// <summary>A song to start from: intro, verse, chorus, verse, chorus, outro, each with its default texture.</summary>
    public IReadOnlyList<SectionPlan> DefaultSections() =>
    [
        new(SongSectionKind.Intro, 4, Textures[SongSectionKind.Intro][0]),
        new(SongSectionKind.Verse, 8, Textures[SongSectionKind.Verse][0]),
        new(SongSectionKind.Chorus, 8, Textures[SongSectionKind.Chorus][0]),
        new(SongSectionKind.Verse, 8, Textures[SongSectionKind.Verse][0]),
        new(SongSectionKind.Chorus, 8, Textures[SongSectionKind.Chorus][0]),
        new(SongSectionKind.Outro, 2, Textures[SongSectionKind.Outro][0]),
    ];
}

/// <summary>One section of a planned song: what it is, how many bars, how the guitar plays it.</summary>
public sealed record SectionPlan(SongSectionKind Kind, int Bars, Texture Texture)
{
    public const int MaxBars = 16;
}

/// <summary>How fast the song goes, from the style's own tempo: only the tempo changes, never the note values.</summary>
public enum TempoFeel { Slow, Balanced, Fast }

/// <summary>Everything the builder needs: a style, one of its moods, the sections, the tempo and the seed of the riffs.</summary>
public sealed record SongPlan(SongStyle Style, SongMood Mood, IReadOnlyList<SectionPlan> Sections, int Seed = 0, TempoFeel Feel = TempoFeel.Balanced,
    bool WithBand = true, int? Key = null)
{
    /// <summary>The style in the chosen key (its lowest tonic); the style's own when none is chosen.</summary>
    public SongStyle KeyedStyle => Key is { } key && key != Style.TonicMidi ? Style with { TonicMidi = key } : Style;

    /// <summary>The style's tempo for a feel: a quarter slower or a fifth faster, to the nearest 5 BPM.</summary>
    public static int TempoFor(SongStyle style, TempoFeel feel) => feel switch
    {
        TempoFeel.Slow => (int)Math.Round(style.Tempo * 0.75 / 5) * 5,
        TempoFeel.Fast => (int)Math.Round(style.Tempo * 1.2 / 5) * 5,
        _ => style.Tempo,
    };

    public int Tempo => TempoFor(Style, Feel);

    public static SongPlan Default(SongStyle style) => new(style, style.Moods[0], style.DefaultSections());
}

/// <summary>The styles offered, grouped by genre in this order.</summary>
public static class SongStyles
{
    private static Dictionary<SongSectionKind, Texture[]> Textures(Texture[] intro, Texture[] verse, Texture[] chorus, Texture[] bridge, Texture[] outro,
        Texture[] preChorus, Texture[] breakdown) =>
        new()
        {
            [SongSectionKind.Intro] = intro, [SongSectionKind.Verse] = verse, [SongSectionKind.PreChorus] = preChorus,
            [SongSectionKind.Chorus] = chorus, [SongSectionKind.Bridge] = bridge, [SongSectionKind.Breakdown] = breakdown,
            [SongSectionKind.Outro] = outro, [SongSectionKind.Interlude] = intro,
        };

    /// <summary>Heavy and melodic metal: standard tuning, E minor, a galloping drive.</summary>
    public static SongStyle HeavyMetal { get; } = new("HeavyMetal", "Metal", "DistortionElectric", Tuning.Standard, 40, ScaleType.NaturalMinor, 140,
        [
            new("Heroic", "i bVI bVII bVII", "bVI bVII i i"),
            new("Epic", "i bVII bVI bVII", "bVI bIII bVII i"),
            new("Sad", "i bVI bIII bVII", "iv i bVI V"),
            new("Dark", "i bII i bVII", "i bII bIII i"),
            new("Defiant", "i iv bVI bVII", "bIII bVII iv i"),
            new("Driving", "i i bVII bVI", "bVI bVII bIII i"),
        ],
        Textures(
            [Texture.Riff, Texture.PowerChords, Texture.Ring],
            [Texture.Gallop, Texture.Pedal, Texture.Riff],
            [Texture.PowerChords, Texture.Gallop, Texture.Riff],
            [Texture.Riff, Texture.Pedal, Texture.PowerChords],
            [Texture.Ring, Texture.PowerChords],
            [Texture.PowerChords, Texture.Pedal], [Texture.Ring, Texture.Pedal]));

    /// <summary>Thrash and heavier: drop D, the open low string as a pedal, faster.</summary>
    public static SongStyle HeavierMetal { get; } = new("HeavierMetal", "Metal", "DistortionElectric", Tuning.Presets[1], 38, ScaleType.Phrygian, 170,
        [
            new("Aggressive", "i i bII i", "bVI bVII i i"),
            new("Grim", "i bV i bII", "bVI bV bII i"),
            new("Dark", "i bII i bVII", "i bII bIII i"),
            new("Menacing", "i bII bVII i", "bVI bII i i"),
        ],
        Textures(
            [Texture.Riff, Texture.Pedal, Texture.Ring],
            [Texture.Pedal, Texture.Riff, Texture.Gallop],
            [Texture.PowerChords, Texture.Riff, Texture.Pedal],
            [Texture.Riff, Texture.Gallop, Texture.PowerChords],
            [Texture.Ring, Texture.PowerChords],
            [Texture.PowerChords, Texture.Pedal], [Texture.Ring, Texture.Pedal]));

    /// <summary>Rock: overdrive, power chords in E major.</summary>
    public static SongStyle Rock { get; } = new("Rock", "Rock", "OverdriveElectric", Tuning.Standard, 40, ScaleType.Major, 120,
        [
            new("Anthem", "I V vi IV", "vi IV I I"),
            new("Swagger", "I bVII IV I", "IV bVII I I"),
            new("Classic", "I IV V IV", "IV V I I"),
            new("Highway", "I II IV I", "vi V IV IV"),
            new("Bold", "I III IV IV", "IV V vi V"),
            new("Gritty", "I bVII bVI bVII", "bVI bVII I I"),
        ],
        Textures(
            [Texture.Riff, Texture.PowerChords, Texture.Ring],
            [Texture.ChuggedChords, Texture.Riff, Texture.PowerChords],
            [Texture.PowerChords, Texture.ChuggedChords],
            [Texture.Riff, Texture.ChuggedChords],
            [Texture.Ring, Texture.PowerChords],
            [Texture.ChuggedChords, Texture.PowerChords], [Texture.Ring, Texture.Riff]));

    /// <summary>Acoustic: open chords in G, picked and strummed.</summary>
    public static SongStyle Acoustic { get; } = new("Acoustic", "Acoustic", "SteelAcoustic", Tuning.Standard, 43, ScaleType.Major, 90,
        [
            new("Hopeful", "I V vi IV", "IV I V V"),
            new("Nostalgic", "vi IV I V", "IV V I I"),
            new("Sweet", "I vi IV V", "IV V I I"),
            new("Calm", "I IV I V", "vi IV I V"),
            new("Wistful", "vi V IV V", "IV I V vi"),
        ],
        Textures(
            [Texture.Picking, Texture.Ring],
            [Texture.Picking, Texture.Strum],
            [Texture.Strum, Texture.Picking],
            [Texture.Picking, Texture.Strum],
            [Texture.Ring, Texture.Picking],
            [Texture.Strum, Texture.Picking], [Texture.Picking, Texture.Ring]),
        OpenChords: true);

    /// <summary>Pop: a clean electric in G, open chords picked in the verse and strummed in the chorus, four on the floor.</summary>
    public static SongStyle Pop { get; } = new("Pop", "Pop", "CleanElectric", Tuning.Standard, 43, ScaleType.Major, 115,
        [
            new("Uplifting", "IV V vi vi", "IV V vi I"),
            new("Bright", "I V vi IV", "IV I V V"),
            new("Bittersweet", "vi IV I V", "IV V iii vi"),
            new("Warm", "I iii IV V", "IV V I vi"),
            new("Dreamy", "I IV vi V", "vi V IV I"),
        ],
        Textures(
            [Texture.Picking, Texture.Ring],
            [Texture.Picking, Texture.Strum],
            [Texture.Strum, Texture.Picking],
            [Texture.Picking, Texture.Strum],
            [Texture.Ring, Texture.Picking],
            [Texture.Strum, Texture.Picking], [Texture.Picking, Texture.Ring]),
        OpenChords: true);

    public static IReadOnlyList<SongStyle> All { get; } = [HeavyMetal, HeavierMetal, Rock, Pop, Acoustic];
}
