using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>Phrase playback logic, with a fake sound service that records what it is asked to do.</summary>
public class PlaybackTests
{
    private sealed class FakeSound : ISoundService
    {
        public Instrument Instrument { get; set; } = new SteelAcoustic();
        public bool IsLowLatency => true;
        public double Position { get; set; }
        public List<string> Calls { get; } = [];
        public Phrase? LastPhrase { get; private set; }
        public double LastStart { get; private set; }

        public void Play(IPlayable element) => Calls.Add("play " + element.GetType().Name);

        public Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
        {
            (LastPhrase, LastStart) = (phrase, startWhole);
            Calls.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"phrase {Instrument.Name} {phrase.Tempo}bpm from {startWhole:0.###}{(loop ? " loop" : "")}{(paused ? " paused" : "")}{(clicks is { } c ? (c ? " clicks" : " even clicks") : "")}"));
            return Task.CompletedTask;
        }

        public void PausePhrase() => Calls.Add("pause");
        public void ResumePhrase() => Calls.Add("resume");
        public void StopPhrase() => Calls.Add("stop");
        public Task PlayCountInAsync(double bpm, int beats)
        {
            Calls.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"count-in {beats} at {bpm:0}"));
            return Task.CompletedTask;
        }
        public void SeekPhrase(double whole) => Calls.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"seek {whole:0.###}"));
        public bool IsPhrasePlaying { get; set; } = true;
        public bool IsPhrasePaused => false;
        public double? PhrasePositionWhole => Position;
    }

    [Fact]
    public void Explore_plays_clicked_notes_with_the_chosen_style_and_leaves_the_phrase_alone()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        var before = vm.Phrase;
        vm.IsExploring = true;
        Assert.True(vm.IsExploring);
        Assert.False(vm.IsLaneActive);
        Assert.All(vm.Dots, d => Assert.True(d.IsGhost));    // your notes stay, faintly

        vm.IsStaccato = true;                                   // shapes the notes you try, not the step
        vm.FretClickedCommand.Execute((1, 3));
        Assert.Contains(vm.Dots, d => d is { StringIndex: 1, Fret: 3, IsGhost: false }); // lit like a played note
        vm.AddStepCommand.Execute(null);
        vm.DeleteStepCommand.Execute(null);
        Assert.Same(before, vm.Phrase);
        Assert.Equal("play Phrase", sound.Calls.Last());

        vm.IsExploring = false;
        Assert.False(vm.IsStaccato);                            // back to the selected step's own style
        Assert.True(vm.IsLaneActive);
    }

    [Fact]
    public void Arpeggio_loops_the_chord_string_by_string_until_play_is_pressed_again()
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound) { ModeIndex = (int)BuildMode.Chord };
        vm.IsArpeggio = true;
        vm.IsArpeggioLooped = true;
        vm.ArpeggioBpm = 90;
        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase Acoustic 90bpm from 0 loop", sound.Calls.Last());
        var strings = sound.LastPhrase!.Steps.Select(s => Assert.Single(s.Notes).StringIndex).ToList();
        Assert.Equal(strings.OrderBy(i => i), strings);         // thick to thin
        Assert.Equal("■", vm.PlayButtonText);

        vm.PlayCommand.Execute(null);
        Assert.Equal("stop", sound.Calls.Last());
        Assert.Equal("▶", vm.PlayButtonText);
    }

    [Fact]
    public void Loop_works_in_every_theory_section_and_stops_in_the_editor()
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound) { ModeIndex = (int)BuildMode.Scale };
        vm.IsArpeggioLooped = true;
        vm.PlayCommand.Execute(null);
        Assert.Equal("■", vm.PlayButtonText);
        foreach (var mode in new[] { BuildMode.Chord, BuildMode.Interval, BuildMode.Note })
        {
            vm.ModeIndex = (int)mode;
            Assert.True(vm.IsArpeggioPlaying);
            Assert.NotEmpty(sound.LastPhrase!.Steps);
        }
        Assert.Single(sound.LastPhrase!.Steps); // the note
        vm.ModeIndex = (int)BuildMode.Phrase;
        Assert.False(vm.IsArpeggioPlaying);
        Assert.Equal("stop", sound.Calls.Last());
    }

    private static (MainViewModel vm, FakeSound sound) PhraseOfFourQuarters()
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound) { ModeIndex = (int)BuildMode.Phrase, Bpm = 100 };
        foreach (var fret in new[] { 5, 7, 8, 10 })
        {
            if (fret != 5) vm.AddStepCommand.Execute(null);
            vm.FretClickedCommand.Execute((0, fret));
        }
        sound.Calls.Clear();
        return (vm, sound);
    }

    [Theory]
    [InlineData(BuildMode.Scale)]
    [InlineData(BuildMode.Chord)]
    [InlineData(BuildMode.Interval)]
    [InlineData(BuildMode.Note)]
    public void Theory_played_once_stops_at_the_second_press(BuildMode mode)
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound) { ModeIndex = (int)mode };
        vm.PlayCommand.Execute(null);
        Assert.StartsWith("phrase Acoustic", sound.Calls.Last());
        Assert.EndsWith("from 0", sound.Calls.Last()); // not looped
        Assert.Equal("■", vm.PlayButtonText);
        vm.PlayCommand.Execute(null);
        Assert.Equal("stop", sound.Calls.Last());
        Assert.Equal("▶", vm.PlayButtonText);
    }

    [Fact]
    public void Other_notes_end_what_is_played_once_but_the_tempo_does_not()
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound) { ModeIndex = (int)BuildMode.Scale };
        vm.PlayCommand.Execute(null);
        vm.ArpeggioBpm = 90;
        Assert.Equal("■", vm.PlayButtonText);
        Assert.Equal(90, sound.LastPhrase!.Tempo);
        vm.SelectRootCommand.Execute(2);
        Assert.Equal("▶", vm.PlayButtonText);
        Assert.Equal("stop", sound.Calls.Last());
    }

    [Fact]
    public void After_writing_the_last_step_the_whole_phrase_is_played()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.IsStaccato = true;
        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase Acoustic 100bpm from 0", sound.Calls.Last());
        vm.StopPhraseCommand.Execute(null);

        vm.AddStepCommand.Execute(null); // an empty one at the end changes nothing
        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase Acoustic 100bpm from 0", sound.Calls.Last());
        vm.StopPhraseCommand.Execute(null);

        vm.SelectStepCommand.Execute(3); // chosen by hand: from there
        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase Acoustic 100bpm from 0.75", sound.Calls.Last());
        vm.StopPhraseCommand.Execute(null);

        vm.SelectStepCommand.Execute(1);
        vm.IsStaccato = true; // edited in the middle: from there, as before
        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase Acoustic 100bpm from 0.25", sound.Calls.Last());
    }

    [Fact]
    public void Play_starts_from_the_selected_step()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(2);
        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase Acoustic 100bpm from 0.5", sound.Calls.Single());
    }

    [Fact]
    public void Clicking_a_step_while_playing_jumps_there()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(0);
        vm.PlayCommand.Execute(null);
        vm.SelectStepCommand.Execute(3);
        Assert.Equal("seek 0.75", sound.Calls.Last());
    }

    [Fact]
    public void Clicking_a_step_while_paused_jumps_there_and_play_goes_on_from_it()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.PlayCommand.Execute(null);
        vm.PlayCommand.Execute(null); // pause
        sound.Calls.Clear();
        vm.SelectStepCommand.Execute(2);
        vm.PlayCommand.Execute(null);
        Assert.Equal(["seek 0.5", "resume"], sound.Calls);
    }

    [Fact]
    public void A_note_beyond_the_shown_frets_reveals_more_of_the_neck()
    {
        var vm = new MainViewModel(new FakeSound()) { VisibleFrets = 15 };
        PhraseStep Step(int fret) => new(NoteDuration.Quarter, [new VoicingNote(5, fret, 64 + fret)]);
        vm.RevealFrets([Step(3), Step(15)]);
        Assert.Equal(15, vm.VisibleFrets);
        vm.RevealFrets([Step(3), Step(20)]);
        Assert.Equal(20, vm.VisibleFrets);
        vm.RevealFrets([Step(3)]);
        Assert.Equal(20, vm.VisibleFrets); // doesn't jump back
    }

    [Fact]
    public void The_metronome_meter_sets_the_bars_of_the_tab_strip()
    {
        var (vm, _) = PhraseOfFourQuarters();
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.SelectedMeter = vm.Meters.First(m => (int)m.Value == 3);
        Assert.Equal(3, vm.Phrase.BeatsPerBar);
        Assert.Contains(nameof(MainViewModel.PhraseBarStarts), changed);
        Assert.Equal(0.75, vm.PhraseBarStarts[1], 6);
        vm.SelectedMeter = vm.Meters.First(m => (int)m.Value == 0); // even clicks: the bars stay
        Assert.Equal(3, vm.Phrase.BeatsPerBar);
    }

    [Fact]
    public void Both_header_switches_and_the_label_setting_work()
    {
        var (vm, _) = PhraseOfFourQuarters();
        vm.SetExploringCommand.Execute(true);
        Assert.True(vm.IsExploring);
        vm.SetExploringCommand.Execute(false);
        Assert.False(vm.IsExploring);
        vm.ModeIndex = (int)BuildMode.Scale;
        vm.SetIsolateShapeCommand.Execute(false);
        Assert.False(vm.IsolateShape);
        vm.SetIsolateShapeCommand.Execute(true);
        Assert.True(vm.IsolateShape);
        vm.SelectedLabelMode = vm.LabelModes[1];
        Assert.True(vm.ShowDegrees);
        Assert.Same(vm.LabelModes[1], vm.SelectedLabelMode);
    }

    [Fact]
    public void Pause_and_resume_keep_the_place()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.PlayCommand.Execute(null);
        vm.PlayCommand.Execute(null);
        vm.PlayCommand.Execute(null);
        Assert.Equal(["pause", "resume"], sound.Calls.Skip(1));
    }

    [Fact]
    public void Tone_change_carries_on_from_the_same_place()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(0);
        vm.PlayCommand.Execute(null);
        sound.Position = 0.4;
        vm.SelectedTone = vm.Tones.Single(t => t.Label == "Overdrive");
        Assert.Equal("phrase Overdrive 100bpm from 0.4", sound.Calls.Last());
    }

    [Fact]
    public void Tone_change_while_paused_stays_paused()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(0);
        vm.PlayCommand.Execute(null);
        vm.PlayCommand.Execute(null);  // pause
        sound.Position = 0.25;
        vm.SelectedTone = vm.Tones.Single(t => t.Label == "Nylon");
        Assert.Equal("phrase Nylon 100bpm from 0.25 paused", sound.Calls.Last());
        Assert.Equal(MainViewModel.PlayState.Paused, vm.PhraseState);
    }

    [Fact]
    public void Speed_changes_the_tempo_on_the_fly()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(0);
        vm.PlayCommand.Execute(null);
        sound.Position = 0.5;
        vm.SpeedPercent = 50;
        Assert.Equal("phrase Acoustic 50bpm from 0.5", sound.Calls.Last());
        Assert.Equal("50 BPM     50 %", vm.SpeedText);

        vm.SpeedPercent = 3;    // clamped
        Assert.Equal(10, vm.SpeedPercent);
        vm.SpeedPercent = 999;
        Assert.Equal(200, vm.SpeedPercent);
    }

    [Fact]
    public void Loop_on_while_playing_a_short_phrase_loops_all_of_it()
    {
        var (vm, sound) = PhraseOfFourQuarters();   // one bar of 4/4
        vm.SelectStepCommand.Execute(1);
        vm.PlayCommand.Execute(null);
        vm.IsLooping = true;
        Assert.False(vm.HasRange);
        Assert.EndsWith("loop", sound.Calls.Last());
    }

    [Fact]
    public void Retuning_moves_frets_instantly_and_refuses_impossible_notes()
    {
        var (vm, _) = PhraseOfFourQuarters();
        var dropD = vm.Tunings.Single(t => t.Name == "Drop D");

        Assert.True(vm.SetTuning(dropD));
        Assert.Equal([7, 9, 10, 12], vm.PhraseSteps.Select(s => s.Notes[0].Fret)); // same notes, two frets higher
        Assert.Contains(vm.Dots, d => d is { StringIndex: 0, Fret: 12 });          // the selected one

        // in Drop D put the low D (open string) into the phrase, then try to go back to standard
        vm.AddStepCommand.Execute(null);
        vm.FretClickedCommand.Execute((0, 0));
        Assert.False(vm.SetTuning(Tuning.Standard));
        Assert.Equal("Drop D", vm.SelectedTuning.Name);                            // nothing changed
        Assert.Contains("lower than the open E", vm.Status);
    }

    [Fact]
    public void Tuning_buttons_change_one_string()
    {
        var vm = new MainViewModel();
        vm.TuneDownCommand.Execute(0);
        vm.TuneDownCommand.Execute(0);
        Assert.Equal("Drop D", vm.SelectedTuning.Name);
        Assert.Equal("D", vm.TuningStrings[0].Note);
        Assert.Equal("-2", vm.TuningStrings[0].OffsetText);
        vm.TuneUpCommand.Execute(5);
        Assert.Equal("Custom", vm.SelectedTuning.Name);
    }

    [Fact]
    public void Step_styles_are_set_on_all_notes_of_the_step()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(1);
        Assert.False(vm.IsLetRing);                        // made in Everpoint: plain, stops at its length
        vm.IsLetRing = true;
        Assert.True(vm.PhraseSteps[1].Notes[0].Style!.LetRing);

        vm.IsPalmMute = true;
        vm.IsLetRing = false;
        vm.IsAccent = true;
        var style = vm.PhraseSteps[1].Notes[0].Style!;
        Assert.True(style.PalmMute);
        Assert.False(style.LetRing);
        Assert.Equal(1, style.Accent);
        Assert.Equal("PM >", vm.PhraseSteps[1].Marks);
        Assert.Equal("play Phrase", sound.Calls.Last());   // the step is played so you hear it

        vm.IsGhost = true;
        Assert.False(vm.IsAccent);                         // accent and ghost exclude each other
        vm.IsStaccato = true;
        Assert.True(vm.PhraseSteps[1].Notes[0].Style!.Staccato);
    }

    [Fact]
    public void Slides_of_a_step_are_chosen_in_one_menu()
    {
        var (vm, _) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(0);
        Assert.False(vm.CanSlideOn);                       // nothing before the first step
        Assert.True(vm.CanSlide);
        vm.IsSlideFromBelow = true;
        Assert.Equal(-3, vm.PhraseSteps[0].Notes[0].Style!.SlideFrom);
        Assert.False(vm.IsSlideOn);
        vm.IsSlideFromAbove = true;                        // one or the other
        Assert.False(vm.IsSlideFromBelow);
        vm.IsSlideDown = true;
        Assert.True(vm.HasSlide && vm.IsSlideDown && vm.IsSlideFromAbove);
        Assert.Equal("sl sl↘", vm.PhraseSteps[0].Marks);

        for (var i = 1; i < 4; i++)
        {
            vm.SelectStepCommand.Execute(i);
            var before = vm.PhraseSteps[i - 1].Notes[0];
            var note = vm.PhraseSteps[i].Notes[0];
            Assert.Equal(before.StringIndex == note.StringIndex && before.Midi != note.Midi, vm.CanSlideOn);
            if (!vm.CanSlideOn) continue;
            vm.IsSlideOn = true;
            Assert.Equal((true, (double)(before.Midi - note.Midi)), (vm.PhraseSteps[i].Notes[0].Style!.Legato, vm.PhraseSteps[i].Notes[0].Style!.SlideFrom));
            Assert.True(vm.IsSlideOn);
            Assert.False(vm.IsHammerOn || vm.IsPullOff || vm.IsSlideFromAbove || vm.IsSlideFromBelow); // a slide is a thing of its own
            vm.IsHammerOn = vm.CanHammerOn; vm.IsPullOff = vm.CanPullOff;
            Assert.False(vm.IsSlideOn);
            vm.IsSlideOn = true;
            vm.IsSlideRepicked = true;                     // a shift slide: picked again on arrival
            Assert.Equal((false, (double)(before.Midi - note.Midi)), (vm.PhraseSteps[i].Notes[0].Style!.Legato, vm.PhraseSteps[i].Notes[0].Style!.SlideFrom));
            Assert.True(vm.IsSlideOn && vm.IsSlideRepicked);
            vm.IsSlideRepicked = false;
            Assert.True(vm.PhraseSteps[i].Notes[0].Style!.Legato);
            vm.IsSlideOn = false;
            Assert.False(vm.HasSlide || vm.IsHammerOn || vm.IsPullOff || vm.IsSlideRepicked);
        }
    }

    [Fact]
    public void A_tied_step_cannot_be_styled_and_does_not_break_the_preview()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(1);
        vm.IsTied = true;                     // step 2 now holds step 1
        Assert.False(vm.CanStyle);
        vm.IsPalmMute = true;                 // ignored, no exception
        Assert.Null(vm.PhraseSteps[1].Notes[0].Style);
    }

    private static Everpoint.Core.Import.GuitarProFile Song(string title, int fret) => Everpoint.Core.Import.GuitarProFile.FromXml($"""
        <GPIF><Score><Title>{title}</Title></Score>
          <Tracks><Track id="0"><Name>Gtr</Name><InstrumentSet><Type>electricGuitar</Type></InstrumentSet></Track></Tracks>
          <MasterBars><MasterBar><Time>4/4</Time><Bars>0</Bars></MasterBar><MasterBar><Time>4/4</Time><Bars>0</Bars></MasterBar></MasterBars>
          <Bars><Bar id="0"><Voices>0</Voices></Bar></Bars>
          <Voices><Voice id="0"><Beats>0 0 0 0</Beats></Voice></Voices>
          <Beats><Beat id="0"><Rhythm ref="0" /><Notes>0</Notes></Beat></Beats>
          <Notes><Note id="0"><Properties><Property name="String"><String>0</String></Property><Property name="Fret"><Fret>{fret}</Fret></Property><Property name="Midi"><Number>{40 + fret}</Number></Property></Properties></Note></Notes>
          <Rhythms><Rhythm id="0"><NoteValue>Quarter</NoteValue></Rhythm></Rhythms>
        </GPIF>
        """);

    [Fact]
    public void Pause_clear_open_another_song_play_plays_the_new_song()
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound);
        vm.OpenSong(Song("First", 3), 0);
        vm.PlayCommand.Execute(null);
        vm.PlayCommand.Execute(null);               // pause
        vm.ClearPhraseCommand.Execute(null);
        Assert.Equal(MainViewModel.PlayState.Stopped, vm.PhraseState); // clearing stops the sound

        vm.OpenSong(Song("Second", 7), 0);
        vm.SelectStepCommand.Execute(5);            // a step in the second bar
        sound.Calls.Clear();
        vm.PlayCommand.Execute(null);

        Assert.Equal("phrase Acoustic 100bpm from 1.25", sound.Calls.Single());
        Assert.Equal(7, sound.LastPhrase!.Steps[0].Notes[0].Fret);    // the second song, not the paused first one
    }

    [Fact]
    public void Editing_a_paused_phrase_stops_it_so_play_starts_fresh()
    {
        var (vm, sound) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(0);
        vm.PlayCommand.Execute(null);
        vm.PlayCommand.Execute(null);               // pause
        vm.SelectStepCommand.Execute(1);
        vm.FretClickedCommand.Execute((1, 2));      // edit while paused
        Assert.Equal(MainViewModel.PlayState.Stopped, vm.PhraseState);
        sound.Calls.Clear();
        vm.PlayCommand.Execute(null);
        Assert.StartsWith("phrase", sound.Calls.Single());
        Assert.Equal(2, sound.LastPhrase!.Steps[1].Notes.Count);       // the edited version
    }

    private static Phrase Run(NoteDuration d, int count)
    {
        var board = new Fretboard(fretCount: 24);
        return new Phrase(Enumerable.Range(0, count).Select(i => PhraseStep.Rest(d).Toggle(board, 0, 5 + i % 5)).ToList());
    }

    [Fact]
    public void Upcoming_notes_auto_hides_them_in_fast_runs_and_shows_them_in_slow_ones()
    {
        var fast = Run(NoteDuration.Sixteenth, 40);      // 16ths at 120 BPM = 125 ms each
        Assert.Empty(MainViewModel.UpcomingSteps(fast, 10, playing: true, MainViewModel.GhostMode.Auto, 120));

        var slow = Run(NoteDuration.Quarter, 40);        // quarters at 100 BPM = 600 ms each
        Assert.Equal([11, 12], MainViewModel.UpcomingSteps(slow, 10, playing: true, MainViewModel.GhostMode.Auto, 100));

        // below 100 BPM Auto shows nothing ahead, however long the notes are
        Assert.Empty(MainViewModel.UpcomingSteps(slow, 10, playing: true, MainViewModel.GhostMode.Auto, 99));

        // editing (not playing) and "Always" keep the preview; "Off" never shows it
        Assert.Equal(6, MainViewModel.UpcomingSteps(fast, 10, playing: false, MainViewModel.GhostMode.Auto, 120).Count);
        Assert.Equal(6, MainViewModel.UpcomingSteps(fast, 10, playing: true, MainViewModel.GhostMode.Always, 120).Count);
        Assert.Empty(MainViewModel.UpcomingSteps(slow, 10, playing: false, MainViewModel.GhostMode.Off, 54));
    }

    [Fact]
    public void Upcoming_notes_are_off_until_switched_on()
    {
        var (vm, _) = PhraseOfFourQuarters();
        vm.SelectStepCommand.Execute(1);
        Assert.Equal("Off", vm.SelectedGhostMode.Label);
        Assert.DoesNotContain(vm.Dots, d => d.IsGhost);
        vm.SelectedGhostMode = vm.GhostModes.Single(m => m.Label == "Auto");
        Assert.Contains(vm.Dots, d => d.IsGhost);
    }
}
