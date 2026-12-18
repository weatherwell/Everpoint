using Everpoint.App.ViewModels;
using Everpoint.Core.Export;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

public class FingeringTests
{
    private static MainViewModel Editor(params (int String, int Fret)[][] steps)
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        foreach (var step in steps)
        {
            vm.AddStepCommand.Execute(null);
            foreach (var (s, f) in step) vm.FretClickedCommand.Execute((s, f));
        }
        return vm;
    }

    [Fact]
    public void A_finger_is_written_on_the_note_shown_on_its_dot_and_kept_in_a_link()
    {
        var vm = Editor([(2, 7)]);
        Assert.True(vm.CanFinger);
        vm.SelectedFinger = vm.Fingers[3];
        Assert.Equal(3, vm.PhraseSteps[0].Notes[0].Style!.Finger);
        Assert.Contains(vm.Dots, d => d is { StringIndex: 2, Fret: 7, Finger: "3" });
        Assert.Null(vm.PhraseSteps[0].Marks);                       // nothing in the tab, it is not heard

        var link = PhraseLink.Write(vm.Phrase, Tuning.Standard.OpenStringsMidi, null)!;
        Assert.Equal(3, PhraseLink.Read(PhraseLink.Prefix + link)!.Phrase.Steps[0].Notes[0].Style!.Finger);
    }

    [Fact]
    public void The_same_note_elsewhere_is_tried_and_then_kept_or_left()
    {
        var vm = Editor([(1, 5)], [(2, 7)], [(2, 9)]);              // D on the A string; then A and B on the D string
        vm.SelectStepCommand.Execute(1);
        // the A on the D string, fret 7, is also on the A string at 12, the G string at 2, the low E at 17
        Assert.Contains(vm.Places, p => p.Value.Equals((1, 12)));
        Assert.Contains(vm.Places, p => p.Value.Equals((3, 2)));
        Assert.Equal((2, 7), vm.SelectedPlace!.Value);

        vm.SelectedPlace = vm.Places.Single(p => p.Value.Equals((1, 12)));
        Assert.True(vm.IsTryingPlace);
        Assert.Equal(7, vm.PhraseSteps[1].Notes[0].Fret);           // nothing written yet
        Assert.Equal(2, vm.PhraseSteps[1].Notes[0].StringIndex);
        Assert.Contains(vm.Dots, d => d is { StringIndex: 1, Fret: 12, IsGhost: false });

        vm.BackToWrittenPlaceCommand.Execute(null);
        Assert.False(vm.IsTryingPlace);
        Assert.DoesNotContain(vm.Dots, d => d is { StringIndex: 1, Fret: 12, IsGhost: false });

        vm.SelectedPlace = vm.Places.Single(p => p.Value.Equals((1, 12)));
        vm.KeepPlaceCommand.Execute(null);
        Assert.Equal((1, 12), (vm.PhraseSteps[1].Notes[0].StringIndex, vm.PhraseSteps[1].Notes[0].Fret));
        Assert.Equal(57, vm.PhraseSteps[1].Notes[0].Midi);
        vm.UndoCommand.Execute(null);
        Assert.Equal(2, vm.PhraseSteps[1].Notes[0].StringIndex);
    }

    [Fact]
    public void A_place_is_tried_after_a_finger_is_chosen()
    {
        var vm = Editor([(1, 5)], [(2, 7)]);
        vm.SelectStepCommand.Execute(1);
        vm.SelectedFinger = vm.Fingers[3];
        vm.SelectedPlace = vm.Places.Single(p => p.Value.Equals((1, 12)));
        Assert.True(vm.IsTryingPlace);
        Assert.Equal((1, 12), vm.SelectedPlace!.Value);
    }

    [Fact]
    public void A_chord_needs_one_of_its_notes_picked_and_its_strings_are_taken()
    {
        var vm = Editor([(1, 3), (2, 5)]);
        Assert.True(vm.NeedsOneNote);
        Assert.Empty(vm.Places);
        vm.SelectNoteCommand.Execute((0, 2));
        Assert.False(vm.NeedsOneNote);
        Assert.DoesNotContain(vm.Places, p => p.Value is (1, _));   // the A string holds the other note
    }
}
