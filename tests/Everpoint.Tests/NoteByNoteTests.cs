using Everpoint.App.ViewModels;
using Everpoint.Core.Export;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

/// <summary>Every note of a step is played its own way: one muted string in a chord, a unison bend, a hammer-on under a held note.</summary>
public class NoteByNoteTests
{
    private static readonly Fretboard Board = new(fretCount: 24);

    /// <summary>The editor with these notes, one list per step (string, fret); the last step is selected.</summary>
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

    private static VoicingNote On(MainViewModel vm, int stringIndex, int step = 0) => vm.PhraseSteps[step].Notes.Single(n => n.StringIndex == stringIndex);

    private static double At(float[] x, double hz, int start, int count)
    {
        double re = 0, im = 0;
        for (var i = 0; i < count; i++)
        {
            var w = (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / count)) * x[start + i];
            re += w * Math.Cos(2 * Math.PI * hz * i / 44100);
            im += w * Math.Sin(2 * Math.PI * hz * i / 44100);
        }
        return Math.Sqrt(re * re + im * im) / count;
    }

    [Fact]
    public void One_string_of_a_chord_is_muted_and_the_others_sound()
    {
        var vm = Editor([(1, 3), (2, 5), (3, 5)]);
        Assert.Equal(["All notes", "A 3", "D 5", "G 5"], vm.NoteTargets.Select(t => t.Label));
        vm.SelectNoteCommand.Execute((0, 2));
        Assert.Equal("D 5", vm.SelectedNoteTarget!.Label);
        vm.IsDead = true;
        Assert.True(vm.IsDead);
        Assert.Equal(2, vm.SelectedString);                         // the same note stays chosen
        Assert.Equal([false, true, false], vm.PhraseSteps[0].Notes.Select(n => n.Style?.Dead ?? false));
        Assert.Equal("x", vm.PhraseSteps[0].Marks);

        vm.SelectNoteCommand.Execute((0, 2));                       // once more: all of them
        Assert.Equal(-1, vm.SelectedString);
        Assert.False(vm.IsDead);                                    // not every note is muted

        vm.FretClickedCommand.Execute((2, 5));                      // the muted note taken off
        Assert.Null(vm.PhraseSteps[0].Marks);
    }

    [Fact]
    public void Another_step_or_a_note_taken_off_goes_back_to_all_notes()
    {
        var vm = Editor([(1, 3), (2, 5)], [(1, 5), (2, 7)]);
        vm.SelectNoteCommand.Execute((1, 2));
        Assert.Equal((1, 2), (vm.SelectedStep, vm.SelectedString));
        vm.FretClickedCommand.Execute((2, 7));
        Assert.Equal(-1, vm.SelectedString);
        vm.SelectNoteCommand.Execute((0, 1));
        vm.SelectStepCommand.Execute(1);
        Assert.Equal(-1, vm.SelectedString);
        Assert.Single(vm.NoteTargets);                              // one note: nothing to choose from
    }

    [Fact]
    public void Unison_bend_moves_one_string_and_leaves_the_other()
    {
        var vm = Editor([(3, 9), (4, 5)]);                          // the same E on two strings, two semitones apart before the bend
        vm.SelectNoteCommand.Execute((0, 3));
        vm.SelectedBend = vm.Bends[2];
        Assert.Equal(2, On(vm, 3).Technique!.BendSemitones);
        Assert.Null(On(vm, 4).Technique);
        Assert.Equal([3], vm.Sounding!.Techniques!.Keys);
        vm.SelectNoteCommand.Execute((0, 3));
        Assert.Null(vm.SelectedBend);                               // the two differ

        // heard: after the bend there is nothing left at the pitch it began from
        var renderer = new WaveRenderer(3, new CleanElectric());
        new Phrase([new PhraseStep(NoteDuration.Whole, [new VoicingNote(3, 9, 64, Technique: new Articulation(2)), new VoicingNote(4, 1, 60)])], 120).Play(renderer);
        var x = new float[44100 * 2];
        new WaveStream(renderer, loop: false).Read(x);
        double bent = At(x, Note.FrequencyOfMidi(66), 22050, 30000), from = At(x, Note.FrequencyOfMidi(64), 22050, 30000);
        double still = At(x, Note.FrequencyOfMidi(60), 22050, 30000), moved = At(x, Note.FrequencyOfMidi(62), 22050, 30000);
        Assert.True(bent > from * 10);
        Assert.True(still > moved * 10);
    }

    [Fact]
    public void Unison_bend_survives_the_library_and_guitar_pro()
    {
        var phrase = new Phrase([new PhraseStep(NoteDuration.Half,
            [new VoicingNote(3, 9, Board.GetMidiAt(3, 9), Technique: new Articulation(2)), new VoicingNote(4, 7, Board.GetMidiAt(4, 7), new NoteStyle(Dead: true))])]);
        void Check(Phrase p)
        {
            Assert.Equal(2, p.Steps[0].Notes[0].Technique!.MaxBend);
            Assert.Null(p.Steps[0].Notes[1].Technique);
            Assert.Equal([false, true], p.Steps[0].Notes.Select(n => n.Style?.Dead ?? false));
        }
        var dir = Directory.CreateTempSubdirectory("everpoint-unison").FullName;
        try
        {
            var library = new JsonElementRepository(Path.Combine(dir, "library.json"));
            library.Save(new SavedConstruction("u", phrase));
            Check((Phrase)library.LoadAll()[0].Element);
            var gp = Path.Combine(dir, "u.gp");
            File.WriteAllBytes(gp, GuitarProExport.FromPhrase(phrase, "u", Tuning.Standard, 27));
            Check(GuitarProFile.Open(gp).ToPhrase(0));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void A_bend_saved_for_the_whole_step_goes_to_its_fretted_notes()
    {
        var step = new PhraseStep(NoteDuration.Half, [new VoicingNote(3, 9, 64), new VoicingNote(5, 0, 64)], Technique: new Articulation(1));
        var loaded = new Phrase([step, step with { Tied = true }]).Steps;
        Assert.Null(loaded[0].Technique);
        Assert.Equal([1, null], loaded[0].Notes.Select(n => n.Technique?.BendSemitones));
        Assert.All(loaded[1].Notes, n => Assert.Null(n.Technique));  // a tie holds what is there
    }

    [Fact]
    public void Hammer_on_needs_a_lower_note_before_and_pull_off_a_higher_one()
    {
        var vm = Editor([(3, 5)], [(3, 7)], [(3, 5)], [(3, 5)], [(4, 5)]);
        (bool, bool)[] expected = [(false, false), (true, false), (false, true), (false, false), (false, false)];
        for (var i = 0; i < expected.Length; i++)
        {
            vm.SelectStepCommand.Execute(i);
            Assert.Equal(expected[i], (vm.CanHammerOn, vm.CanPullOff));
        }
        vm.SelectStepCommand.Execute(1);
        vm.IsHammerOn = true;
        Assert.Equal((true, false), (vm.IsHammerOn, vm.IsPullOff));
        vm.SelectStepCommand.Execute(2);
        vm.IsPullOff = true;
        Assert.Equal((false, true), (vm.IsHammerOn, vm.IsPullOff));
        Assert.Contains("|-5-h7-p5-5-", TextTab.Write(vm.Phrase, vm.OpenStringNames));

        vm.SelectStepCommand.Execute(1);
        vm.IsDead = true;                                            // a muted string: no pitch to hammer on…
        Assert.False(vm.IsHammerOn);
        vm.IsPullOff = false;
        vm.SelectStepCommand.Execute(2);
        vm.IsPullOff = false;
        Assert.False(vm.CanPullOff);                                 // …or to pull off from
    }

    [Fact]
    public void One_string_is_hammered_on_while_the_other_is_picked()
    {
        var vm = Editor([(2, 5), (3, 5)], [(2, 7), (3, 5)]);
        vm.SelectStepCommand.Execute(1);
        Assert.True(vm.CanHammerOn);
        vm.IsHammerOn = true;                                        // for all notes: only where it is possible
        Assert.Equal((true, false), (On(vm, 2, 1).Style!.Legato, On(vm, 3, 1).Style!.Legato));
        vm.SelectNoteCommand.Execute((1, 3));
        Assert.False(vm.CanHammerOn || vm.CanPullOff);
    }

    [Fact]
    public void A_bend_from_a_file_can_be_changed()
    {
        var curve = new Articulation(Curve: [new(0, 0), new(0.5, 2), new(1, 0)]);
        var vm = Editor([(3, 7)]);
        vm.Apply(new Phrase([new PhraseStep(NoteDuration.Half, [new VoicingNote(3, 7, 62, Technique: curve)])]));
        vm.SelectStepCommand.Execute(0);
        Assert.Equal(("Full", true), (vm.SelectedBend!.Label, vm.IsRelease));
        vm.SelectedBend = vm.Bends[1];
        Assert.Equal(new Articulation(1, Release: true), On(vm, 3).Technique);
    }

    // ---- Loops of any steps ----

    [Fact]
    public void A_part_from_the_middle_of_a_bar_keeps_the_beat_and_the_tempo()
    {
        var steps = Enumerable.Range(0, 16).Select(_ => PhraseStep.Rest(NoteDuration.Eighth)).ToList(); // two bars
        var song = new Phrase(steps, 120, 4, [new PhraseBar(4, 4), new PhraseBar(4, 4, TempoScale: 2)]);
        var part = song.Range(5, 11).WithTempo(120);                  // from the "and" of 3 to the 2nd beat of the next bar
        Assert.Equal(7 / 8.0, part.Length, 9);
        Assert.Equal([0.125, 0.375, 0.625], part.Beats().Select(b => Math.Round(b.At, 6)));
        Assert.Equal([false, true, false], part.Beats().Select(b => b.First));
        Assert.Equal(3 * 0.25 + 4 * 0.125, part.SecondsAt(part.Length), 6); // the second bar is twice as fast
    }

    [Fact]
    public void A_loop_of_one_short_step_sounds_without_gaps_or_bursts()
    {
        var one = new Phrase([new PhraseStep(NoteDuration.Sixteenth, [new VoicingNote(1, 3, 48)])], 240);
        var renderer = new WaveRenderer(1, new OverdriveElectric());
        one.Play(renderer);
        var stream = new WaveStream(renderer, loop: true);
        var x = new float[44100 * 4];
        Assert.Equal(x.Length, stream.Read(x));
        Assert.True(x.All(v => float.IsFinite(v) && Math.Abs(v) <= 1));
        double Loud(int s) => Math.Sqrt(x.Skip(s * 22050).Take(22050).Average(v => (double)v * v));
        Assert.InRange(Loud(7) / Loud(1), 0.8, 1.25);
    }
}
