using Everpoint.Core.Localization;
using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>Mathematical model of a guitar neck.</summary>
public sealed class Fretboard
{
    public const int DefaultFretCount = 15;

    public Fretboard(Tuning? tuning = null, int fretCount = DefaultFretCount)
    {
        if (fretCount is < 1 or > 24)
            throw new ArgumentOutOfRangeException(nameof(fretCount), fretCount, "Fret count must be 1–24");
        Tuning = tuning ?? Tuning.Standard;
        FretCount = fretCount;
    }

    public Tuning Tuning { get; }

    public int FretCount { get; }

    public int StringCount => Tuning.StringCount;

    /// <summary>Pitch class at a string/fret.</summary>
    public int GetNoteAt(int stringIndex, int fret) => NoteNames.Mod12(GetMidiAt(stringIndex, fret));

    /// <summary>MIDI number at a string/fret (useful for playing the exact pitch).</summary>
    public int GetMidiAt(int stringIndex, int fret)
    {
        if (stringIndex < 0 || stringIndex >= StringCount)
            throw new FretOutOfRangeException(Loc.Format(CoreText.Error_StringOutside, stringIndex, StringCount - 1));
        if (fret < 0 || fret > FretCount)
            throw new FretOutOfRangeException(Loc.Format(CoreText.Error_FretOutside, fret, FretCount));
        return Tuning.OpenStringsMidi[stringIndex] + fret;
    }

    /// <summary>All places where the given pitch class sounds.</summary>
    public IEnumerable<FretPosition> FindPositions(int pitchClass)
    {
        var pc = NoteNames.Mod12(pitchClass);
        for (var s = 0; s < StringCount; s++)
            for (var f = 0; f <= FretCount; f++)
                if (GetNoteAt(s, f) == pc)
                    yield return new FretPosition(s, f, pc);
    }
}
