using Everpoint.App.ViewModels;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

public class SelectionTests
{
    /// <summary>Eighths on the low string, frets 0, 3, 0, 5, 0, 7.</summary>
    private static MainViewModel Riff()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.SelectedDuration = vm.Durations[3];
        foreach (var fret in new[] { 0, 3, 0, 5, 0, 7 })
        {
            vm.AddStepCommand.Execute(null);
            vm.FretClickedCommand.Execute((0, fret));
        }
        return vm;
    }

    [Fact]
    public void Dragged_over_steps_take_a_style_and_a_length_at_once_undoably()
    {
        var vm = Riff();
        vm.SelectStepCommand.Execute(1);
        vm.ExtendSelectionCommand.Execute(4);
        Assert.True(vm.IsMultiSelected);
        Assert.Equal((1, 4), (vm.SelectionFirst, vm.SelectionLast));

        vm.IsPalmMute = true;
        Assert.Equal([false, true, true, true, true, false], vm.PhraseSteps.Select(s => s.Notes[0].Style?.PalmMute ?? false));
        Assert.True(vm.IsMultiSelected);                            // still selected after it
        Assert.True(vm.IsPalmMute);

        vm.SelectedDuration = vm.Durations[4];                     // sixteenths
        Assert.Equal(4, vm.PhraseSteps.Count(s => s.Duration.Base == NoteDuration.Sixteenth));
        Assert.False(vm.CanStyleOne);                               // slides and harmonics: one step only

        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        Assert.All(vm.PhraseSteps, s => Assert.Null(s.Notes[0].Style));
    }

    [Fact]
    public void Loop_goes_round_exactly_the_selection_and_a_click_selects_one_step_again()
    {
        var vm = Riff();
        vm.SelectStepCommand.Execute(4);
        vm.ExtendSelectionCommand.Execute(2);                       // dragged backwards
        vm.IsLooping = true;
        Assert.Equal((2, 4), (vm.RangeStart, vm.RangeEnd));
        vm.SelectStepCommand.Execute(3);
        Assert.False(vm.IsMultiSelected);
    }

    [Fact]
    public void A_selection_is_copied_pasted_after_a_clicked_step_and_deleted()
    {
        var vm = Riff();
        vm.SelectStepCommand.Execute(0);
        vm.ExtendSelectionCommand.Execute(1);
        vm.CopyStepsCommand.Execute(null);
        vm.SelectStepCommand.Execute(5);
        vm.PasteStepsCommand.Execute(null);
        Assert.Equal([0, 3, 0, 5, 0, 7, 0, 3], vm.PhraseSteps.Select(s => s.Notes[0].Fret));

        vm.SelectStepCommand.Execute(2);
        vm.ExtendSelectionCommand.Execute(5);
        vm.DeleteStepCommand.Execute(null);
        Assert.Equal([0, 3, 0, 3], vm.PhraseSteps.Select(s => s.Notes[0].Fret));
        Assert.False(vm.IsMultiSelected);

        vm.SelectAllStepsCommand.Execute(null);
        Assert.Equal((0, 3), (vm.SelectionFirst, vm.SelectionLast));
    }
}
