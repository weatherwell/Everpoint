using Everpoint.Core.Localization;
using System.Globalization;
using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>A single sound.</summary>
public class Note : MusicElement
{
    public const int DurationMs = 600;

    [JsonConstructor]
    public Note(int root, int octave = PlaybackOctave) : base(root)
    {
        Octave = octave;
        Validate();
    }

    /// <summary>Creates a note from a name: "A", "F#", "Bb", optionally with an octave ("A4", "C#3").</summary>
    public Note(string name) : this(ParseName(name).pitchClass, ParseName(name).octave) { }

    public int Octave { get; }

    /// <summary>Frequency in Hz, equal temperament, A4 = 440 Hz.</summary>
    [JsonIgnore]
    public double Frequency => FrequencyOfMidi(ToMidi(Root, Octave));

    [JsonIgnore]
    public override string Name => NoteNames.ToName(Root);

    public override IReadOnlyList<int> GetPitchClasses() => [Root];

    public override void Play(IAudioPlayer player) => player.PlayTone(Frequency, DurationMs);

    public override string Describe() =>
        Loc.Format(CoreText.Note_Describe, $"{Name}{Octave}", Frequency.ToString("0.##", CultureInfo.InvariantCulture));

    public override void Validate()
    {
        base.Validate();
        if (Octave is < 0 or > 8)
            throw new InvalidNoteException(Loc.Format(CoreText.Error_OctaveOutside, Octave));
    }

    protected override MusicElement WithRoot(int newRoot) => new Note(newRoot, Octave);

    public static int ToMidi(int pitchClass, int octave) => (octave + 1) * 12 + pitchClass;

    public static double FrequencyOfMidi(int midi) => 440.0 * Math.Pow(2, (midi - 69) / 12.0);

    private static (int pitchClass, int octave) ParseName(string name)
    {
        var s = name?.Trim() ?? "";
        var digits = s.Length - s.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').Length;
        var octave = PlaybackOctave;
        if (digits > 0)
        {
            octave = int.Parse(s[^digits..]);
            s = s[..^digits];
        }
        return (NoteNames.Parse(s), octave);
    }
}
