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
    public override string Name =>
        NoteNames.ToName(Root) + Quality.Suffix() + string.Concat(_extensions.Select(e => e.Symbol()));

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
    }

    public override string Describe()
    {
        var text = $"{base.Describe()}. Mood: {Quality.Mood()}";
        return _extensions.Count == 0 ? text : $"{text}; {string.Join("; ", _extensions.Select(e => e.Mood()))}";
    }

    /// <summary>Extensions are labelled as 9/11/13 instead of 2/4/6.</summary>
    public override string GetDegreeLabel(int pitchClass)
    {
        var distance = NoteNames.Mod12(pitchClass - Root);
        foreach (var e in _extensions)
            if (e.Semitones() > 12 && NoteNames.Mod12(e.Semitones()) == distance)
                return e.Symbol();
        return base.GetDegreeLabel(pitchClass);
    }

    protected override MusicElement WithRoot(int newRoot) => new Chord(newRoot, Quality, _extensions);

    private IEnumerable<int> SemitoneOffsets() =>
        Quality.Formula().Concat(_extensions.Select(e => e.Semitones())).Order();
}
