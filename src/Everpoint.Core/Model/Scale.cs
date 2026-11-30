using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;

namespace Everpoint.Core.Model;

/// <summary>A scale: an ordered set of notes used to build melodies.</summary>
public class Scale : MusicElement
{
    public const int NoteDurationMs = 350;

    public Scale(int root, ScaleType type) : base(root) => Type = type;

    public ScaleType Type { get; }

    /// <summary>Steps from the root in semitones.</summary>
    [JsonIgnore]
    public IReadOnlyList<int> Formula => Type.Formula();

    [JsonIgnore]
    public string Mood => Type.Mood();

    [JsonIgnore]
    public override string Name => $"{NoteNames.ToName(Root)} {Type.DisplayName()}";

    public override IReadOnlyList<int> GetPitchClasses() =>
        Formula.Select(step => NoteNames.Mod12(Root + step)).ToList();

    /// <summary>Notes one after another, bottom to top, ending on the octave.</summary>
    public override void Play(IAudioPlayer player)
    {
        foreach (var f in FrequenciesFromRoot(Formula.Append(12)))
            player.PlayTone(f, NoteDurationMs);
    }

    public override string Describe() => $"{base.Describe()}. Mood: {Mood}";

    /// <summary>In Lydian the raised 4th is written ♯4, not ♭5.</summary>
    public override string GetDegreeLabel(int pitchClass)
    {
        if (Type == ScaleType.Lydian && NoteNames.Mod12(pitchClass - Root) == 6)
            return "♯4";
        return base.GetDegreeLabel(pitchClass);
    }

    protected override MusicElement WithRoot(int newRoot) => new Scale(newRoot, Type);
}
