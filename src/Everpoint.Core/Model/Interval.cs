using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;

namespace Everpoint.Core.Model;

/// <summary>Two notes a given distance apart.</summary>
public class Interval : MusicElement
{
    public const int NoteDurationMs = 500;

    private static readonly string[] Names =
    [
        "unison", "minor second", "major second", "minor third", "major third", "perfect fourth",
        "tritone", "perfect fifth", "minor sixth", "major sixth", "minor seventh", "major seventh", "octave",
    ];

    public Interval(int root, int semitones) : base(root)
    {
        Semitones = semitones;
        Validate();
    }

    /// <summary>Distance in semitones, 1–12.</summary>
    public int Semitones { get; }

    [JsonIgnore]
    public int Top => NoteNames.Mod12(Root + Semitones);

    [JsonIgnore]
    public string IntervalName => Names[Semitones];

    [JsonIgnore]
    public override string Name => $"{NoteNames.ToName(Root)} – {IntervalName}";

    public override IReadOnlyList<int> GetPitchClasses() => Semitones == 12 ? [Root] : [Root, Top];

    /// <summary>First one note after the other, then both together.</summary>
    public override void Play(IAudioPlayer player)
    {
        var freqs = FrequenciesFromRoot([0, Semitones]).ToList();
        foreach (var f in freqs) player.PlayTone(f, NoteDurationMs);
        player.PlayTogether(freqs, NoteDurationMs * 2);
    }

    public override void Validate()
    {
        base.Validate();
        if (Semitones is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(Semitones), Semitones, "Interval must be 1–12 semitones");
    }

    protected override MusicElement WithRoot(int newRoot) => new Interval(newRoot, Semitones);
}
