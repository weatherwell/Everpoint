using System.Globalization;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>Practising a phrase: loop a part (A–B), count-in, undo / redo of edits.</summary>
public class PracticeTests
{
    private sealed class FakeSound : ISoundService
    {
        public Instrument Instrument { get; set; } = new SteelAcoustic();
        public bool IsLowLatency => true;
        public List<string> Calls { get; } = [];
        public Phrase? LastPhrase { get; private set; }
        public double Position { get; set; }

        public void Play(IPlayable element) => Calls.Add("play");
        public Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
        {
            LastPhrase = phrase;
            Calls.Add(string.Create(CultureInfo.InvariantCulture, $"phrase {phrase.Steps.Count} steps from {startWhole:0.###}{(loop ? " loop" : "")}{(paused ? " paused" : "")}{(clicks is { } c ? (c ? " clicks" : " even clicks") : "")}"));
            return Task.CompletedTask;
        }
        public Task PlayCountInAsync(double bpm, int beats)
        {
            Calls.Add(string.Create(CultureInfo.InvariantCulture, $"count-in {beats} at {bpm:0}"));
            return Task.CompletedTask;
        }
        public void PausePhrase() => Calls.Add("pause");
        public void ResumePhrase() => Calls.Add("resume");
        public void StopPhrase() => Calls.Add("stop");
        public void SeekPhrase(double whole) => Calls.Add(string.Create(CultureInfo.InvariantCulture, $"seek {whole:0.###}"));
        public bool IsPhrasePlaying => true;
        public bool IsPhrasePaused => false;
        public double? PhrasePositionWhole => Position;
    }

    /// <summary>Six quarter-note steps on the low E string: frets 0, 1, 2, 3, 4, 5.</summary>
    private static (MainViewModel vm, FakeSound sound) SixQuarters()
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound) { ModeIndex = (int)BuildMode.Phrase, Bpm = 100 };
        for (var fret = 0; fret < 6; fret++)
        {
            if (fret > 0) vm.AddStepCommand.Execute(null);
            vm.FretClickedCommand.Execute((0, fret));
        }
        sound.Calls.Clear();
        return (vm, sound);
    }

    [Fact]
    public void Range_of_a_phrase_starts_fresh_and_keeps_tempo_and_meter()
    {
        var steps = Enumerable.Range(0, 4).Select(_ => PhraseStep.Rest(NoteDuration.Quarter)).ToList();
        steps[2] = steps[2] with { Tied = true };
        var phrase = new Phrase(steps, 90, 3);
        var part = phrase.Range(2, 3);
        Assert.Equal(2, part.Steps.Count);
        Assert.False(part.Steps[0].Tied);  // a part can't begin with a tie
        Assert.Equal(90, part.Tempo);
        Assert.Equal(3, part.BeatsPerBar);
    }

    [Fact]
    public void A_dragged_loop_plays_only_that_part()
    {
        var (vm, sound) = SixQuarters();
        vm.SelectStepCommand.Execute(1);
        vm.SetLoopCommand.Execute((1, 3));    // edges dragged to steps 1…3
        Assert.True(vm.HasRange);
        Assert.True(vm.IsLooping);
        Assert.Equal((1, 3), (vm.RangeStart, vm.RangeEnd));

        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase 3 steps from 0 loop", sound.Calls.Last());
        Assert.Equal(1, sound.LastPhrase!.Steps[0].Notes[0].Fret); // the part starts at fret 1

        vm.SelectStepCommand.Execute(2);      // inside the part: jump within it
        Assert.Equal("seek 0.25", sound.Calls.Last());
        Assert.True(vm.HasRange);
    }

    [Fact]
    public void Loop_on_loops_the_bar_of_the_selected_step_and_off_plays_the_whole_phrase()
    {
        var (vm, sound) = SixQuarters();     // 4/4: bar 1 = steps 0…3, bar 2 = steps 4…7 once more come
        for (var i = 0; i < 14; i++)          // … and on to five bars: long enough to loop a bar of it
        {
            vm.AddStepCommand.Execute(null);
            vm.FretClickedCommand.Execute((0, 1));
        }
        vm.SelectStepCommand.Execute(5);
        vm.IsLooping = true;
        Assert.Equal((4, 7), (vm.RangeStart, vm.RangeEnd));
        vm.SelectStepCommand.Execute(2);
        vm.IsLooping = false;
        Assert.False(vm.HasRange);
        vm.IsLooping = true;
        Assert.Equal((0, 3), (vm.RangeStart, vm.RangeEnd));
    }

    [Fact]
    public void Loop_on_a_short_phrase_loops_all_of_it()
    {
        var (vm, sound) = SixQuarters();     // two bars: made from scratch, meant to go round whole
        vm.SelectStepCommand.Execute(5);
        vm.IsLooping = true;
        Assert.False(vm.HasRange);
        Assert.True(vm.IsLooping);
    }

    [Fact]
    public void A_picked_part_is_copied_and_pasted_after_itself_undoably()
    {
        var (vm, sound) = SixQuarters();     // frets 0…5 on the low string
        vm.SelectStepCommand.Execute(1);
        vm.SetLoopCommand.Execute((1, 2));
        vm.CopyStepsCommand.Execute(null);
        Assert.True(vm.CanPasteSteps);
        vm.PasteStepsCommand.Execute(null);
        Assert.Equal([0, 1, 2, 1, 2, 3, 4, 5], vm.PhraseSteps.Select(s => s.Notes[0].Fret));
        Assert.Equal(4, vm.SelectedStep);    // the last one put in
        vm.PasteStepsCommand.Execute(null);  // the part is gone now: after the selected step
        Assert.Equal([0, 1, 2, 1, 2, 1, 2, 3, 4, 5], vm.PhraseSteps.Select(s => s.Notes[0].Fret));
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        Assert.Equal(6, vm.PhraseSteps.Count);
    }

    [Fact]
    public void A_click_outside_the_part_goes_back_to_the_whole_phrase()
    {
        var (vm, sound) = SixQuarters();
        vm.SelectStepCommand.Execute(0);
        vm.SetLoopCommand.Execute((0, 1));
        vm.PlayCommand.Execute(null);
        sound.Calls.Clear();

        vm.SelectStepCommand.Execute(4);
        Assert.False(vm.HasRange);
        Assert.Equal(["stop", "phrase 6 steps from 1"], sound.Calls); // the whole phrase, from step 4
    }

    [Fact]
    public void Editing_the_steps_clears_the_part()
    {
        var (vm, _) = SixQuarters();
        vm.SelectStepCommand.Execute(1);
        vm.SetLoopCommand.Execute((1, 2));
        vm.DeleteStepCommand.Execute(null);
        Assert.False(vm.HasRange);
    }

    [Fact]
    public void Count_in_clicks_one_bar_then_the_waiting_phrase_starts()
    {
        var (vm, sound) = SixQuarters();
        vm.IsCountIn = true;
        vm.SelectStepCommand.Execute(0);
        vm.PlayCommand.Execute(null);
        Assert.Equal(["phrase 6 steps from 0 paused", "count-in 4 at 100", "resume"], sound.Calls);

        sound.Calls.Clear();
        vm.PlayCommand.Execute(null);         // pause
        vm.PlayCommand.Execute(null);         // continue: no count-in in the middle of the phrase
        Assert.Equal(["pause", "resume"], sound.Calls);
    }

    [Fact]
    public void Count_in_follows_the_meter()
    {
        var (vm, sound) = SixQuarters();
        vm.SelectedMeter = vm.Meters.First(m => (int)m.Value == 3);
        vm.IsCountIn = true;
        vm.PlayCommand.Execute(null);
        Assert.Contains("count-in 3 at 100", sound.Calls);
    }

    [Fact]
    public void Count_in_clicks_are_exactly_one_bar_at_any_speed()
    {
        var clicks = ClickTrackRenderer.RenderCountIn(12, 4);     // 10 % of 120 BPM
        Assert.Equal(4 * 60.0 / 12 * WaveRenderer.SampleRate, clicks.Length, 1);
        Assert.Empty(ClickTrackRenderer.RenderCountIn(100, 0));
    }

    [Fact]
    public void Undo_and_redo_walk_through_phrase_edits()
    {
        var (vm, _) = SixQuarters();
        Assert.True(vm.CanUndo);
        vm.SelectStepCommand.Execute(5);
        vm.DeleteStepCommand.Execute(null);
        Assert.Equal(5, vm.PhraseSteps.Count);

        vm.UndoCommand.Execute(null);
        Assert.Equal(6, vm.PhraseSteps.Count);
        Assert.Equal(5, vm.SelectedStep);     // the selection comes back too
        Assert.True(vm.CanRedo);

        vm.RedoCommand.Execute(null);
        Assert.Equal(5, vm.PhraseSteps.Count);

        vm.UndoCommand.Execute(null);
        vm.FretClickedCommand.Execute((1, 3)); // a new edit after undo: redo is gone
        Assert.False(vm.CanRedo);
    }

    [Fact]
    public void Clear_can_be_undone()
    {
        var (vm, _) = SixQuarters();
        vm.ClearPhraseCommand.Execute(null);
        Assert.Empty(vm.PhraseSteps);
        vm.UndoCommand.Execute(null);
        Assert.Equal(6, vm.PhraseSteps.Count);
    }

    [Fact]
    public void An_opened_phrase_starts_a_fresh_history()
    {
        var (vm, _) = SixQuarters();
        vm.ImportPhrase(new Phrase([PhraseStep.Rest(NoteDuration.Whole)]));
        Assert.False(vm.CanUndo);
        Assert.False(vm.CanRedo);
    }
}
