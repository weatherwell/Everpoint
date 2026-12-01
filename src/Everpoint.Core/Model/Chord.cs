using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>A chord: a basic triad (quality) plus optional extensions.</summary>
public class Chord : MusicElement
{
    public const int DurationMs = 1200;

    // Encapsulation: the list can only be changed through AddExtension / RemoveExtension.
    private readonly List<ChordExtension> _extensions = [];

    public Chord(int root, ChordQuality quality) : base(root) => Quality = quality;

    [JsonConstructor] // extensions go through AddExtension, so a file can't contain an invalid chord
    public Chord(int root, ChordQuality quality, params IReadOnlyList<ChordExtension> extensions) : this(root, quality)
    {
        foreach (var e in extensions) AddExtension(e);
    }

    public ChordQuality Quality { get; }

    public IReadOnlyList<ChordExtension> Extensions => _extensions;

    /// <summary>Built automatically: A + minor + 7 → "Am7".</summary>
    [JsonIgnore]
    public override string Name => NoteNames.ToName(Root) + Symbol;

    /// <summary>
    /// The chord symbol without the root, written the way guitarists read it:
    /// major + 9 → "add9", major + 7 + 9 → "9", minor + maj7 → "m(maj7)", diminished + 7 → "m7♭5",
    /// diminished + 6 (the same note as 𝄫7) → "dim7", sus4 + 7 → "7sus4", dominant + ♯9 → "7♯9".
    /// </summary>
    [JsonIgnore]
    public string Symbol
    {
        get
        {
            bool Has(ChordExtension e) => _extensions.Contains(e);
            bool b7 = Has(ChordExtension.Seventh), maj7 = Has(ChordExtension.MajorSeventh);
            bool six = Has(ChordExtension.Sixth), nine = Has(ChordExtension.Ninth);
            bool eleven = Has(ChordExtension.Eleventh), thirteen = Has(ChordExtension.Thirteenth);

            if (Quality == ChordQuality.Power) return "5";
            if (Quality == ChordQuality.Diminished && six && !b7 && !maj7)
                return "dim7" + Alterations(); // the "6" of a diminished triad is its 𝄫7

            var halfDiminished = Quality == ChordQuality.Diminished && b7;
            var prefix = Quality switch
            {
                ChordQuality.Minor => "m",
                ChordQuality.Diminished => halfDiminished ? "m" : "dim",
                ChordQuality.Augmented => "aug",
                _ => "",
            };

            string core;
            if (b7 || maj7)
            {
                var top = thirteen ? "13" : eleven ? "11" : nine ? "9" : "7"; // the highest stacked tone names the chord
                core = !maj7 ? top : Quality == ChordQuality.Minor ? $"(maj{top})" : $"maj{top}";
                if (six) core += "/6";
                if (halfDiminished) core += "♭5";
            }
            else
            {
                core = six && nine ? "6/9" : six ? "6" : "";
                if (nine && !six) core += "add9";
                if (eleven) core += "add11";
                if (thirteen) core += "add13";
            }

            var sus = Quality switch { ChordQuality.Sus2 => "sus2", ChordQuality.Sus4 => "sus4", _ => "" };
            var alterations = Alterations();
            if (alterations.Length > 0 && !b7 && !maj7) alterations = "add" + alterations;
            return prefix + core + sus + alterations;
        }
    }

    private string Alterations() => string.Concat(
        new[] { ChordExtension.FlatNinth, ChordExtension.SharpNinth, ChordExtension.SharpEleventh, ChordExtension.FlatThirteenth }
            .Where(_extensions.Contains).Select(e => e.Symbol()));

    public override IReadOnlyList<int> GetPitchClasses() =>
        SemitoneOffsets().Select(o => NoteNames.Mod12(Root + o)).Distinct().ToList();

    /// <summary>A chord sounds with all notes at once.</summary>
    public override void Play(IAudioPlayer player) =>
        player.PlayTogether(FrequenciesFromRoot(SemitoneOffsets()), DurationMs);

    // Overloaded AddExtension
    public void AddExtension(ChordExtension ext)
    {
        _extensions.Add(ext);
        try
        {
            Validate();
        }
        catch
        {
            _extensions.RemoveAt(_extensions.Count - 1); // roll back: the chord stays valid
            throw;
        }
    }

    public void AddExtension(string symbol) => AddExtension(ChordExtensionInfo.Parse(symbol));

    public bool RemoveExtension(ChordExtension ext) => _extensions.Remove(ext);

    public override void Validate()
    {
        base.Validate();
        if (_extensions.Count != _extensions.Distinct().Count())
            throw new IncompatibleExtensionException("This extension is already added");
        if (_extensions.Contains(ChordExtension.Seventh) && _extensions.Contains(ChordExtension.MajorSeventh))
            throw new IncompatibleExtensionException("7 and maj7 can't be combined: they are two versions of the same degree");
        if (_extensions.Contains(ChordExtension.Sixth) && _extensions.Contains(ChordExtension.Thirteenth))
            throw new IncompatibleExtensionException("6 and 13 can't be combined: they are the same note");
        if (Quality == ChordQuality.Power && _extensions.Count > 0)
            throw new IncompatibleExtensionException("A power chord is only the root and the fifth: no extensions");

        // natural and altered versions of the same tension: 9 / ♭9 / ♯9, 11 / ♯11, 13 / ♭13
        foreach (var (natural, altered) in new[]
                 {
                     (ChordExtension.Ninth, ChordExtension.FlatNinth), (ChordExtension.Ninth, ChordExtension.SharpNinth),
                     (ChordExtension.Eleventh, ChordExtension.SharpEleventh), (ChordExtension.Thirteenth, ChordExtension.FlatThirteenth),
                 })
            if (_extensions.Contains(natural) && _extensions.Contains(altered))
                throw new IncompatibleExtensionException(
                    $"{natural.Symbol()} and {altered.Symbol()} can't be combined: they are two versions of the same tension");

        // an extension that only repeats a note of the triad (♯9 on a minor chord is its ♭3)
        foreach (var e in _extensions)
        {
            var interval = NoteNames.Mod12(e.Semitones());
            if (Quality.Formula().Contains(interval))
                throw new IncompatibleExtensionException(
                    $"{e.Symbol()} is already in a {Quality.DisplayName()} chord: it is the same note as its {base.GetDegreeLabel(NoteNames.Mod12(Root + interval))}");
        }
    }

    public override string Describe()
    {
        var text = $"{base.Describe()}. Mood: {Quality.Mood()}";
        return _extensions.Count == 0 ? text : $"{text}; {string.Join("; ", _extensions.Select(e => e.Mood()))}";
    }

    /// <summary>Extensions are labelled as 9/11/13 (♭9, ♯11 …) instead of 2/4/6; ♯5 in augmented, 𝄫7 in dim7.</summary>
    public override string GetDegreeLabel(int pitchClass)
    {
        var distance = NoteNames.Mod12(pitchClass - Root);
        foreach (var e in _extensions)
            if (e.Semitones() > 12 && NoteNames.Mod12(e.Semitones()) == distance)
                return e.Symbol();
        return (Quality, distance) switch
        {
            (ChordQuality.Augmented, 8) => "♯5",
            (ChordQuality.Sus2, 2) => "2",
            (ChordQuality.Diminished, 9) when _extensions.Contains(ChordExtension.Sixth) => "𝄫7",
            _ => base.GetDegreeLabel(pitchClass),
        };
    }

    protected override MusicElement WithRoot(int newRoot) => new Chord(newRoot, Quality, _extensions);

    private IEnumerable<int> SemitoneOffsets() =>
        Quality.Formula().Concat(_extensions.Select(e => e.Semitones())).Order();
}
