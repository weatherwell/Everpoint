using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

/// <summary>UI logic without a window: the view model is plain C#.</summary>
public class MainViewModelTests
{
    private sealed class MemoryRepository : IElementRepository
    {
        public List<SavedConstruction> Items { get; } = [];
        public IReadOnlyList<SavedConstruction> LoadAll() => Items;
        public void Save(SavedConstruction item) => Items.Add(item);
        public void Delete(Guid id) => Items.RemoveAll(i => i.Id == id);
    }

    private sealed class FakeDialogs(string? title, SavedConstruction? toOpen, bool overwrite = true) : IDialogService
    {
        public string? Suggested { get; private set; }
        public int Questions { get; private set; }
        public Task<string?> AskTitleAsync(string suggested) { Suggested = suggested; return Task.FromResult(title ?? suggested); }
        public Task<bool> ConfirmOverwriteAsync(string t) { Questions++; return Task.FromResult(overwrite); }
        public Task<SavedConstruction?> ShowLibraryAsync() => Task.FromResult(toOpen);
        public Task<string?> PickGuitarProFileAsync() => Task.FromResult<string?>(null);
        public Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<Everpoint.Core.Import.GpTrack> tracks) => Task.FromResult<int?>(null);
        public Task ShowAboutAsync() => Task.CompletedTask;
    }

    [Fact]
    public void Starts_with_A_minor_and_dots_on_the_board()
    {
        var vm = new MainViewModel();
        Assert.Equal("Am", vm.Title);
        Assert.NotEmpty(vm.Dots);
        Assert.Single(vm.Notes, n => n.IsSelected);
    }

    [Fact]
    public void Root_button_changes_the_construction()
    {
        var vm = new MainViewModel();
        vm.SelectRootCommand.Execute(0);
        Assert.Equal("Cm", vm.Title);
    }

    [Fact]
    public void In_note_mode_a_fret_click_changes_the_root()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Note };
        vm.FretClickedCommand.Execute((0, 3)); // low E string, 3rd fret = G
        Assert.Equal("G", vm.Title);
    }

    [Fact]
    public void In_other_modes_a_fret_click_keeps_the_construction_and_explains_the_note()
    {
        var vm = new MainViewModel(); // Am
        vm.FretClickedCommand.Execute((0, 3)); // G
        Assert.Equal("Am", vm.Title);
        Assert.StartsWith("G – outside", vm.Status);

        vm.FretClickedCommand.Execute((0, 8)); // C
        Assert.StartsWith("C – degree ♭3 ·", vm.Status);
        Assert.Equal(0, vm.Sounding!.StringIndex);
        Assert.Equal(8, vm.Sounding.Fret);
    }

    [Fact]
    public void Build_from_note_switches_mode_root_and_type()
    {
        var vm = new MainViewModel();
        vm.BuildFrom(7, BuildMode.Interval, 4);
        Assert.Equal("G – major third", vm.Title);
        Assert.True(vm.IsIntervalMode);

        vm.BuildFrom(2, BuildMode.Scale, ScaleType.Dorian);
        Assert.Equal("D dorian", vm.Title);
    }

    [Fact]
    public void Type_lists_are_title_case()
    {
        var vm = new MainViewModel();
        Assert.Contains(vm.ScaleTypes, c => c.Label == "Natural Minor");
        Assert.Contains(vm.ChordQualities, c => c.Label == "Suspended 4th");
        Assert.Contains(vm.IntervalSizes, c => c.Label == "Perfect Fifth" && c.Hint.Contains("core of heavy music"));
    }

    [Fact]
    public void Incompatible_chip_is_switched_back_and_explained()
    {
        var vm = new MainViewModel();
        vm.Extensions.Single(e => e.Extension == ChordExtension.Seventh).IsChecked = true;
        var maj7 = vm.Extensions.Single(e => e.Extension == ChordExtension.MajorSeventh);

        maj7.IsChecked = true;

        Assert.False(maj7.IsChecked);
        Assert.Equal("Am7", vm.Title);
        Assert.Contains("can't be combined", vm.Status);
    }

    [Fact]
    public void Degree_labels_can_be_switched_on()
    {
        var vm = new MainViewModel();
        vm.ShowDegrees = true;
        Assert.Contains(vm.Dots, d => d.Label == "♭3");
    }

    [Fact]
    public void Save_puts_the_current_element_into_the_library()
    {
        var repo = new MemoryRepository();
        var vm = new MainViewModel(repository: repo);
        vm.AttachDialogs(new FakeDialogs("My chord", null));

        vm.SaveCommand.Execute(null);

        var saved = Assert.Single(repo.Items);
        Assert.Equal("My chord", saved.Title);
        Assert.Equal("Am", saved.Element.Name);
    }

    [Fact]
    public void Saving_under_a_name_already_in_the_library_asks_and_overwrites_it()
    {
        var repo = new MemoryRepository();
        var vm = new MainViewModel(repository: repo);
        var dialogs = new FakeDialogs("My chord", null);
        vm.AttachDialogs(dialogs);
        vm.SaveCommand.Execute(null);
        vm.SelectRootCommand.Execute(0);           // now Cm
        vm.SaveCommand.Execute(null);

        Assert.Equal(1, dialogs.Questions);
        Assert.Equal("My chord", dialogs.Suggested); // what came from the library is offered under its own name
        Assert.Equal("Cm", Assert.Single(repo.Items).Element.Name);
    }

    [Fact]
    public void Saving_over_an_item_can_be_cancelled()
    {
        var repo = new MemoryRepository();
        repo.Items.Add(new SavedConstruction("My chord", new Chord(0, ChordQuality.Major)));
        var vm = new MainViewModel(repository: repo);
        vm.AttachDialogs(new FakeDialogs("My chord", null, overwrite: false));
        vm.SaveCommand.Execute(null);
        Assert.Equal("C", Assert.Single(repo.Items).Element.Name);
    }

    [Fact]
    public void Opening_from_the_library_switches_tab_and_pickers()
    {
        var item = new SavedConstruction("Solo", new Scale(4, ScaleType.Blues));
        var vm = new MainViewModel(repository: new MemoryRepository());
        vm.AttachDialogs(new FakeDialogs(null, item));

        vm.LibraryCommand.Execute(null);

        Assert.Equal((int)BuildMode.Scale, vm.ModeIndex);
        Assert.Equal(ScaleType.Blues, vm.SelectedScale.Value);
        Assert.Equal("E blues", vm.Title);
    }

    [Fact]
    public void Each_degree_has_a_colour_picked_from_a_palette_that_closes()
    {
        var vm = new MainViewModel();
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7"], vm.ColorSlots.Select(s => s.Label));
        var third = vm.ColorSlots[2];
        third.OpenPaletteCommand.Execute(null);
        Assert.True(third.IsPaletteOpen);

        var green = third.Palette.First(c => c.Color.ToString().Contains("3e9e5f", StringComparison.OrdinalIgnoreCase));
        third.PickCommand.Execute(green);

        Assert.False(third.IsPaletteOpen);                 // the palette goes away after picking
        Assert.Equal(green.Color, vm.DotColors[2]);         // degree 3
    }

    [Fact]
    public void Dots_know_their_degree()
    {
        var vm = new MainViewModel(); // Am: A root, C third, E fifth
        Assert.Contains(vm.Dots, d => d.Label == "A" && d.Degree == 1);
        Assert.Contains(vm.Dots, d => d.Label == "C" && d.Degree == 3);
        Assert.Contains(vm.Dots, d => d.Label == "E" && d.Degree == 5);
    }

    [Fact]
    public void Tempo_is_kept_between_40_and_220()
    {
        var vm = new MainViewModel { Bpm = 500 };
        Assert.Equal(220, vm.Bpm);
        vm.Bpm = 10;
        Assert.Equal(40, vm.Bpm);
        Assert.Equal("40 BPM", vm.BpmText);
    }

    [Fact]
    public void Isolating_a_shape_shows_one_box_and_offers_the_right_patterns()
    {
        var vm = new MainViewModel();
        vm.BuildFrom(9, BuildMode.Scale, ScaleType.MinorPentatonic);
        Assert.True(vm.IsolateShape);                    // scales start with one shape
        vm.IsolateShape = false;
        var whole = vm.Dots.Count;

        vm.IsolateShape = true;

        Assert.True(vm.IsShapePickerVisible);
        Assert.Equal("Box", vm.ShapeTitle);
        Assert.Equal(5, vm.ShapeOptions.Count);
        Assert.Equal(12, vm.Dots.Count);
        Assert.True(vm.Dots.Count < whole);

        vm.SelectedScale = vm.ScaleTypes.First(c => (ScaleType)c.Value == ScaleType.Major);
        Assert.Equal("3NPS pattern", vm.ShapeTitle);
        Assert.Equal(7, vm.ShapeOptions.Count);
        Assert.Equal(18, vm.Dots.Count);

        vm.ModeIndex = (int)BuildMode.Note;
        Assert.False(vm.IsShapePickerVisible); // a single note has no shapes
        vm.ModeIndex = (int)BuildMode.Interval;
        Assert.False(vm.IsolateShape);         // remembered per mode: intervals start with the whole neck
        vm.ModeIndex = (int)BuildMode.Chord;
        Assert.True(vm.IsolateShape);
    }

    [Fact]
    public void Voicing_mode_builds_a_chord_note_by_note()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Voicing };
        foreach (var (s, f) in new[] { (1, 0), (2, 2), (3, 2), (4, 1), (5, 0) }) // x02210
            vm.FretClickedCommand.Execute((s, f));

        Assert.Equal("Am", vm.Title);
        Assert.Equal(5, vm.Dots.Count);                  // exactly the fretted places
        Assert.Equal(9, vm.Root);

        vm.FretClickedCommand.Execute((4, 1));           // take C off again
        Assert.Equal("A E", vm.Title);

        vm.PlayCommand.Execute(null);
        Assert.Single(vm.Sounding!.Strings);              // strummed: the thickest string first…
        var deadline = DateTime.Now.AddSeconds(2);
        while (vm.Sounding!.Strings.Count < 4 && DateTime.Now < deadline) Thread.Sleep(10);
        Assert.Equal(4, vm.Sounding!.Strings.Count);     // …then every ringing string lights up

        vm.ClearVoicingCommand.Execute(null);
        Assert.Empty(vm.Dots);
    }

    [Fact]
    public void Picking_another_root_slides_the_voicing()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Voicing };
        foreach (var (s, f) in new[] { (0, 1), (1, 3), (2, 3), (3, 2), (4, 1), (5, 1) }) // F barre
            vm.FretClickedCommand.Execute((s, f));
        Assert.Equal("F", vm.Title);

        vm.SelectRootCommand.Execute(7); // G
        Assert.Equal("G", vm.Title);
        Assert.Contains(vm.Dots, d => d is { StringIndex: 0, Fret: 3 });
    }

    [Fact]
    public void A_chord_shape_can_be_edited_as_a_voicing()
    {
        var vm = new MainViewModel();                    // Am
        vm.IsolateShape = true;                          // root on 6th string
        Assert.True(vm.CanEditAsVoicing);

        vm.EditAsVoicingCommand.Execute(null);

        Assert.True(vm.IsVoicingMode);
        Assert.Equal("Am", vm.Title);
        Assert.Equal(6, vm.Dots.Count);                  // 5-7-7-5-5-5
    }

    [Fact]
    public void Root_picker_moves_a_custom_chord_and_brings_it_back()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Voicing };
        Assert.False(vm.IsRootPickerActive); // nothing to move yet
        Assert.DoesNotContain(vm.Notes, n => n.IsSelected);

        foreach (var (s, f) in new[] { (1, 3), (2, 2), (3, 0), (4, 1), (5, 0) }) vm.FretClickedCommand.Execute((s, f));
        Assert.True(vm.IsRootPickerActive);
        Assert.Equal("C", vm.Title);
        Assert.Equal(0, vm.Root);

        for (var root = 1; root < 12; root++)
        {
            vm.SelectRootCommand.Execute(root);
            Assert.Equal(root, Assert.Single(vm.Notes, n => n.IsSelected).PitchClass);
            Assert.Equal(5, vm.Dots.Count);
        }
        vm.SelectRootCommand.Execute(0);
        Assert.Equal([3, 2, 0, 1, 0], vm.Dots.OrderBy(d => d.StringIndex).Select(d => d.Fret));

        vm.ClearVoicingCommand.Execute(null);
        Assert.False(vm.IsRootPickerActive);
    }

    [Fact]
    public void Saved_voicing_opens_in_voicing_mode()
    {
        var board = new Fretboard(fretCount: 24);
        var g = Voicing.Empty.Toggle(board, 0, 3).Toggle(board, 1, 2).Toggle(board, 2, 0)
            .Toggle(board, 3, 0).Toggle(board, 4, 0).Toggle(board, 5, 3);
        var vm = new MainViewModel(repository: new MemoryRepository());
        vm.AttachDialogs(new FakeDialogs(null, new SavedConstruction("Open G", g)));

        vm.LibraryCommand.Execute(null);

        Assert.True(vm.IsVoicingMode);
        Assert.Equal("G", vm.Title);
        Assert.Equal(7, vm.Root);
    }

    [Fact]
    public void Phrase_is_built_step_by_step_with_durations()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        Assert.Equal("1/4", vm.CurrentDuration.ToString());

        vm.FretClickedCommand.Execute((0, 5));                 // first click creates the first step
        vm.SelectedDuration = vm.Durations[3];                 // ♪ changes the selected step
        vm.AddStepCommand.Execute(null);                       // new step with ♪
        vm.FretClickedCommand.Execute((1, 7));
        vm.FretClickedCommand.Execute((2, 7));                 // two notes = a chord step
        vm.IsDotted = true;                                    // that step becomes ♪.
        vm.AddStepCommand.Execute(null);                       // an empty step = rest

        var steps = vm.PhraseSteps;
        Assert.Equal(3, steps.Count);
        Assert.Equal("1/8", steps[0].Duration.ToString());
        Assert.Equal(2, steps[1].Notes.Count);
        Assert.Equal("3/16", steps[1].Duration.ToString());
        Assert.True(steps[2].IsRest);
        Assert.Equal(2, vm.SelectedStep);
        Assert.StartsWith("Phrase - 1 bar", vm.Title);
    }

    [Fact]
    public void Open_string_has_no_bend_or_vibrato()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.FretClickedCommand.Execute((0, 0));
        Assert.False(vm.CanUseTechnique);
        vm.FretClickedCommand.Execute((0, 5));
        Assert.True(vm.CanUseTechnique);
    }

    [Fact]
    public async Task Guitar_pro_export_keeps_the_song_around_an_edited_track()
    {
        var vm = new MainViewModel();
        vm.OpenSong(Everpoint.Core.Import.GuitarProFile.FromXml(GuitarProTests.Gpif), 0);
        vm.SelectStepCommand.Execute(0);
        vm.FretClickedCommand.Execute((2, 7));
        var path = Path.Combine(Path.GetTempPath(), $"everpoint-{Guid.NewGuid():N}.gp");
        try
        {
            await File.WriteAllBytesAsync(path, await vm.ExportBytesAsync("gp", "x"));
            var back = Everpoint.Core.Import.GuitarProFile.Open(path);
            Assert.Equal(2, back.Tracks.Count);
            Assert.Contains(back.ToPhrase(0).Steps[0].Notes, n => n is { StringIndex: 2, Fret: 7 });
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Selecting_a_step_focuses_its_notes_and_shows_its_duration()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.FretClickedCommand.Execute((0, 5));
        vm.SelectedDuration = vm.Durations[1];                 // first step: half
        vm.SelectedDuration = vm.Durations[2];                 // back to quarter for the next…
        vm.AddStepCommand.Execute(null);
        vm.FretClickedCommand.Execute((0, 8));

        vm.SelectStepCommand.Execute(0);

        Assert.Equal(0, vm.SelectedStep);
        Assert.False(Assert.Single(vm.Dots).IsGhost);          // no upcoming notes unless asked for
        Assert.Equal(vm.PhraseSteps[0].Duration, vm.CurrentDuration);

        vm.DeleteStepCommand.Execute(null);
        Assert.Single(vm.PhraseSteps);
    }

    [Fact]
    public void Saved_phrase_opens_with_its_tempo()
    {
        var board = new Fretboard(fretCount: 24);
        var phrase = new Phrase([PhraseStep.Rest(NoteDuration.Quarter).Toggle(board, 0, 3)], tempo: 140);
        var vm = new MainViewModel(repository: new MemoryRepository());
        vm.AttachDialogs(new FakeDialogs(null, new SavedConstruction("Riff", phrase)));

        vm.LibraryCommand.Execute(null);

        Assert.True(vm.IsPhraseMode);
        Assert.Equal(140, vm.Bpm);
        Assert.Single(vm.PhraseSteps);
    }

    [Fact]
    public void Dotted_and_triplet_exclude_each_other()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.SelectedDuration = vm.Durations[3]; // eighth
        vm.IsDotted = true;
        vm.IsTriplet = true;
        Assert.False(vm.IsDotted);
        Assert.Equal("1/12", vm.CurrentDuration.ToString());
        vm.IsDotted = true;
        Assert.False(vm.IsTriplet);
        Assert.Equal("3/16", vm.CurrentDuration.ToString());
    }

    [Fact]
    public void Tie_holds_the_previous_notes_and_follows_their_changes()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.FretClickedCommand.Execute((0, 5));
        Assert.False(vm.CanTie);                 // first step
        vm.AddStepCommand.Execute(null);
        Assert.True(vm.CanTie);

        vm.IsTied = true;
        Assert.True(vm.PhraseSteps[1].Tied);
        Assert.Equal(5, vm.PhraseSteps[1].Notes[0].Fret);

        vm.SelectStepCommand.Execute(0);
        vm.FretClickedCommand.Execute((0, 5));   // take the note off…
        vm.FretClickedCommand.Execute((0, 7));   // …and put another
        Assert.Equal(7, vm.PhraseSteps[1].Notes[0].Fret); // the tie follows
    }

    [Fact]
    public void Three_four_meter_changes_the_bars_and_the_metronome_choice()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.SelectedMeter = vm.Meters[1];         // 3/4
        Assert.Equal(3, vm.PhraseBeatsPerBar);
        vm.SelectedMeter = vm.Meters[2];         // even clicks: bars stay 3/4
        Assert.Equal(3, vm.PhraseBeatsPerBar);
    }

    [Fact]
    public void Play_button_pauses_and_continues_a_phrase()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.FretClickedCommand.Execute((0, 5));
        Assert.Equal("▶", vm.PlayButtonText);

        vm.PlayCommand.Execute(null);
        Assert.Equal(MainViewModel.PlayState.Playing, vm.PhraseState);
        Assert.Equal("❚❚", vm.PlayButtonText);

        vm.PlayCommand.Execute(null);
        Assert.Equal(MainViewModel.PlayState.Paused, vm.PhraseState);

        vm.PlayCommand.Execute(null);
        Assert.Equal(MainViewModel.PlayState.Playing, vm.PhraseState);

        vm.StopPhraseCommand.Execute(null);
        Assert.Equal(MainViewModel.PlayState.Stopped, vm.PhraseState);
        Assert.Equal(-1, vm.PlayingStep);
    }

    [Fact]
    public void Bend_and_vibrato_go_on_the_selected_step()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        Assert.False(vm.CanUseTechnique);                // nothing selected yet
        vm.FretClickedCommand.Execute((3, 7));           // D on the G string
        Assert.True(vm.CanUseTechnique);

        vm.SelectedBend = vm.Bends[2];                   // full
        vm.IsRelease = true;
        vm.IsVibrato = true;

        Assert.Equal(new Articulation(2, true, true), vm.PhraseSteps[0].Notes[0].Technique);
        Assert.Equal("Full", vm.SelectedBend!.Label);

        vm.SelectedBend = vm.Bends[0];
        vm.IsRelease = false;
        vm.IsVibrato = false;
        Assert.Null(vm.PhraseSteps[0].Notes[0].Technique);        // nothing left = no technique
    }
}
