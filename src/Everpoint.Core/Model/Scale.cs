using Everpoint.Core.Localization;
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

    public override string Describe() => $"{base.Describe()}. {Loc.Format(CoreText.Mood, Mood)}";

    /// <summary>Degrees are named the way the scale is spelled: ♯4 in Lydian (not ♭5), ♯2 in Altered (not ♭3).</summary>
    public override string GetDegreeLabel(int pitchClass)
    {
        var spec = Type.Spec();
        var i = spec.Formula.ToList().IndexOf(NoteNames.Mod12(pitchClass - Root));
        return i >= 0 ? spec.DegreeLabels[i] : base.GetDegreeLabel(pitchClass);
    }

    protected override MusicElement WithRoot(int newRoot) => new Scale(newRoot, Type);
}
