using Everpoint.App.ViewModels;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

/// <summary>Theory → editor: what is shown on the neck becomes steps of the phrase being written.</summary>
public class AddToEditorTests
{
    /// <summary>A phrase of three single notes on the low E string (frets 1, 2, 3).</summary>
    private static MainViewModel WithPhrase()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        for (var fret = 1; fret <= 3; fret++)
        {
            vm.AddStepCommand.Execute(null);
            vm.FretClickedCommand.Execute((0, fret));
        }
        return vm;
    }

    private static int[] Frets(MainViewModel vm) => [.. vm.PhraseSteps.Select(s => s.Notes.Count == 1 ? s.Notes[0].Fret : -s.Notes.Count)];

    [Fact]
    public void The_editor_survives_a_trip_to_theory()
    {
        var vm = WithPhrase();
        vm.SelectStepCommand.Execute(1);
        foreach (var mode in new[] { BuildMode.Scale, BuildMode.Chord, BuildMode.Voicing, BuildMode.Interval, BuildMode.Note })
        {
            vm.ModeIndex = (int)mode;
            vm.SelectRootCommand.Execute(5);
        }
        vm.ModeIndex = (int)BuildMode.Phrase;
        Assert.Equal([1, 2, 3], Frets(vm));
        Assert.Equal(1, vm.SelectedStep);
        Assert.Same(vm.Phrase, vm.Current);
    }

    [Theory]
    [InlineData(BuildMode.Chord)]
    [InlineData(BuildMode.Interval)]
    [InlineData(BuildMode.Note)]
    public void One_step_goes_in_after_the_selected_one(BuildMode mode)
    {
        var vm = WithPhrase();
        vm.SelectStepCommand.Execute(0);
        vm.ModeIndex = (int)mode;
        var pitches = vm.Current.GetPitchClasses().Order().ToList();
        vm.AddToEditorCommand.Execute(null);

        Assert.Equal((int)BuildMode.Phrase, vm.ModeIndex); // the editor opens with it
        Assert.Same(vm.Phrase, vm.Current);
        Assert.Equal(4, vm.PhraseSteps.Count);
        Assert.Equal(1, vm.SelectedStep);
        Assert.Equal(pitches, vm.PhraseSteps[1].Notes.Select(n => n.PitchClass).Distinct().Order());
        Assert.Equal([1, 2, 3], vm.PhraseSteps.Where((_, i) => i != 1).Select(s => s.Notes[0].Fret));
    }

    [Fact]
    public void A_chord_goes_in_as_the_info_panel_plays_it()
    {
        var vm = WithPhrase();
        vm.ModeIndex = (int)BuildMode.Chord;
        var notes = vm.Current.GetPitchClasses().Count;

        vm.IsArpeggio = true; // one note in each step, low to high
        vm.AddToEditorCommand.Execute(null);
        var up = vm.PhraseSteps.Skip(3).ToList();
        Assert.True(up.Count >= notes);
        Assert.All(up, s => Assert.Single(s.Notes));
        Assert.Equal(up.Select(s => s.Notes[0].Midi).Order(), up.Select(s => s.Notes[0].Midi));

        vm.ModeIndex = (int)BuildMode.Chord;
        vm.IsArpeggioReversed = true; // and from the top
        vm.AddToEditorCommand.Execute(null);
        var down = vm.PhraseSteps.Skip(3 + up.Count).Take(up.Count).Select(s => s.Notes[0].Midi).ToList();
        Assert.Equal(down.OrderDescending(), down);

        vm.ModeIndex = (int)BuildMode.Chord;
        vm.IsArpeggio = false; // one strum, reversed: an upstroke
        vm.AddToEditorCommand.Execute(null);
        Assert.True(vm.PhraseSteps[vm.SelectedStep].Upstroke);
        Assert.True(vm.PhraseSteps[vm.SelectedStep].Notes.Count > 1);
    }

    [Theory]
    [InlineData(ScaleType.MinorPentatonic, 6)]
    [InlineData(ScaleType.Major, 8)]
    public void A_scale_goes_in_note_by_note_and_one_undo_takes_it_back(ScaleType type, int count)
    {
        var vm = WithPhrase();
        vm.BuildFrom(9, BuildMode.Scale, type);
        vm.AddToEditorCommand.Execute(null);

        var added = vm.PhraseSteps.Skip(3).ToList();
        Assert.Equal(count, added.Count);
        Assert.All(added, s => Assert.Single(s.Notes));
        var midi = added.Select(s => s.Notes[0].Midi).ToList();
        Assert.Equal(midi.Order(), midi);
        Assert.Equal(12, midi[^1] - midi[0]);

        vm.UndoCommand.Execute(null);
        Assert.Equal([1, 2, 3], Frets(vm));
    }

    [Fact]
    public void Adding_twice_puts_the_second_after_the_first()
    {
        var vm = WithPhrase();
        vm.SelectStepCommand.Execute(0);
        vm.ModeIndex = (int)BuildMode.Chord;
        vm.AddToEditorCommand.Execute(null);
        vm.ModeIndex = (int)BuildMode.Interval;
        vm.AddToEditorCommand.Execute(null);
        Assert.True(vm.PhraseSteps[1].Notes.Count >= 3);
        Assert.Equal(2, vm.PhraseSteps[2].Notes.Count);
    }

    [Fact]
    public void A_tied_note_is_not_torn_from_its_start()
    {
        var vm = WithPhrase();
        vm.SelectStepCommand.Execute(2);
        vm.IsTied = true;
        vm.SelectStepCommand.Execute(1);
        vm.ModeIndex = (int)BuildMode.Chord;
        vm.AddToEditorCommand.Execute(null);
        Assert.True(vm.PhraseSteps[2].Tied);
        Assert.True(vm.PhraseSteps[3].Notes.Count >= 3);
    }

    [Fact]
    public void A_custom_chord_goes_in_as_it_is_and_an_empty_one_cannot()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Voicing };
        Assert.False(vm.CanAddToEditor);
        vm.FretClickedCommand.Execute((1, 3));
        vm.FretClickedCommand.Execute((2, 2));
        Assert.True(vm.CanAddToEditor);
        vm.AddToEditorCommand.Execute(null);
        Assert.Equal([(1, 3), (2, 2)], vm.PhraseSteps.Single().Notes.Select(n => (n.StringIndex, n.Fret)).Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_chord_can_always_be_edited_note_by_note(bool isolated)
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Chord };
        vm.IsolateShape = isolated;
        Assert.True(vm.CanEditAsVoicing);
        vm.EditAsVoicingCommand.Execute(null);
        Assert.True(vm.IsVoicingMode);
        Assert.True(Assert.IsType<Voicing>(vm.Current).Notes.Count >= 3);
    }
}
