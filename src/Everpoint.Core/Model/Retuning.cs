using Everpoint.Core.Exceptions;

namespace Everpoint.Core.Model;

/// <summary>
/// Moves fretted notes to another tuning: every note keeps its pitch and string, only the fret changes
/// (open D in Drop D becomes the 2nd fret after tuning the string down… and back). A note lower than the
/// new open string can't be played at all — then nothing is changed and the problem is explained.
/// </summary>
public static class Retuning
{
    public static Voicing Apply(Voicing voicing, Tuning tuning, int fretCount) =>
        new(voicing.Notes.Select(n => Move(n, tuning, fretCount, null)).ToList());

    public static Phrase Apply(Phrase phrase, Tuning tuning, int fretCount)
    {
        var steps = phrase.Steps.Select((s, i) => s with { Notes = s.Notes.Select(n => Move(n, tuning, fretCount, i)).ToList() }).ToList();
        return new Phrase(steps, phrase.Tempo, phrase.BeatsPerBar, phrase.Bars, phrase.Title);
    }

    private static VoicingNote Move(VoicingNote note, Tuning tuning, int fretCount, int? step)
    {
        var fret = note.Midi - tuning.OpenStringsMidi[note.StringIndex];
        if (fret >= 0 && fret <= fretCount) return note with { Fret = fret };

        var name = NoteNames.ToName(note.PitchClass) + (note.Midi / 12 - 1);
        var stringName = $"{6 - note.StringIndex}{(6 - note.StringIndex) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" }} string";
        var where = step is null ? "" : $" (step {step + 1})";
        var open = NoteNames.ToName(tuning.OpenStringsMidi[note.StringIndex] % 12);
        throw new UnplayableNoteException(fret < 0
            ? $"Can't switch to {tuning.Name}: {name} on the {stringName}{where} is lower than the open {open}"
            : $"Can't switch to {tuning.Name}: {name} on the {stringName}{where} would be above fret {fretCount}");
    }
}
