using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

public class TuningTests
{
    [Fact]
    public void Drop_D_lowers_only_the_sixth_string()
    {
        var dropD = Tuning.Presets.Single(t => t.Name == "Drop D");
        Assert.Equal("D A D G B E", dropD.Notes);
        Assert.Equal([-2, 0, 0, 0, 0, 0], dropD.OffsetsFromStandard);
        var board = new Fretboard(dropD, 24);
        Assert.Equal(NoteNames.Parse("D"), board.GetNoteAt(0, 0));
        Assert.Equal(NoteNames.Parse("E"), board.GetNoteAt(0, 2));
    }

    [Fact]
    public void Custom_offsets_find_a_preset_or_make_a_custom_tuning()
    {
        Assert.Equal("Drop D", Tuning.FromOffsets([-2, 0, 0, 0, 0, 0]).Name);
        var custom = Tuning.FromOffsets([0, 0, 0, 0, -1, 0]);
        Assert.Equal("Custom", custom.Name);
        Assert.Equal(58, custom.OpenStringsMidi[4]); // B string down to B♭, the one just below
    }

    [Fact]
    public void Offsets_are_limited() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Tuning.FromOffsets([-13, 0, 0, 0, 0, 0]));

    [Fact]
    public void Scale_positions_follow_the_tuning()
    {
        var eb = Tuning.Presets.Single(t => t.Name == "E♭ Standard");
        var positions = new Note("E").GetPositions(new Fretboard(eb, 24));
        Assert.Contains(positions, p => p is { StringIndex: 0, Fret: 1 }); // E is one fret up on a string tuned to E♭
    }

    private static readonly Tuning DropD = Tuning.Presets.Single(t => t.Name == "Drop D");

    [Fact]
    public void Retuning_keeps_the_pitch_and_moves_the_fret()
    {
        var board = new Fretboard(fretCount: 24);
        var e = Voicing.Empty.Toggle(board, 0, 0);                 // open low E
        var inDropD = Retuning.Apply(e, DropD, 24);
        Assert.Equal(2, inDropD.Notes[0].Fret);                     // the same E is now the 2nd fret
        Assert.Equal(40, inDropD.Notes[0].Midi);
    }

    [Fact]
    public void A_drop_D_note_cannot_go_back_to_standard()
    {
        var dropBoard = new Fretboard(DropD, 24);
        var lowD = new Phrase([PhraseStep.Rest(NoteDuration.Quarter), PhraseStep.Rest(NoteDuration.Quarter).Toggle(dropBoard, 0, 0)]);
        var ex = Assert.Throws<UnplayableNoteException>(() => Retuning.Apply(lowD, Tuning.Standard, 24));
        Assert.Contains("D2 on the 6th string (step 2) is lower than the open E", ex.Message);
    }
}
