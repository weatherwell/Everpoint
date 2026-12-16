using Everpoint.App.ViewModels;
using Everpoint.Core.Export;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>Harmonics: where they lie, how each kind sounds, the editor's buttons, and the way to files and back.</summary>
public class HarmonicTests
{
    private static readonly Fretboard Board = new(Tuning.Standard, 24);

    private static PhraseStep Step(int s, int fret, NoteStyle? style = null) =>
        new PhraseStep(NoteDuration.Quarter, []).WithNotes([new VoicingNote(s, fret, Board.GetMidiAt(s, fret), style?.At(fret))]);

    [Theory]
    [InlineData(12, 0)] [InlineData(7, 12)] [InlineData(5, 19)] [InlineData(4, 24)] [InlineData(9, 19)] [InlineData(19, 0)] [InlineData(24, 0)] [InlineData(16, 12)]
    public void Natural_harmonics_sound_as_high_as_on_a_guitar(int fret, int shift)
    {
        Assert.Equal(shift, Harmonics.NaturalShift(fret));
        Assert.Equal(fret + shift, Harmonics.Above(fret));
    }

    [Fact]
    public void Between_the_nodes_there_is_no_natural_harmonic()
    {
        Assert.All(new[] { 0, 1, 6, 8, 10, 11, 13 }, f => Assert.Null(Harmonics.NaturalShift(f)));
        Assert.False(new NoteStyle(Harmonic: HarmonicKind.Natural).At(6).IsHarmonic);
    }

    public static TheoryData<HarmonicKind, int, int> Kinds() => new()
    {
        { HarmonicKind.Natural, 12, 0 }, { HarmonicKind.Natural, 5, 19 }, { HarmonicKind.Natural, 3, 28 }, { HarmonicKind.Natural, 9, 19 }, { HarmonicKind.Natural, 19, 0 },
        { HarmonicKind.Artificial, 3, 12 }, { HarmonicKind.Pinch, 3, 24 }, { HarmonicKind.Pinch, 5, 19 }, { HarmonicKind.Semi, 3, 28 },
        { HarmonicKind.Tap, 2, 12 }, { HarmonicKind.Feedback, 7, 19 },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_kind_goes_to_guitar_pro_and_back(HarmonicKind kind, int fret, int shift)
    {
        var phrase = new Phrase([Step(2, fret, new NoteStyle(HarmonicShift: shift, Harmonic: kind))]);
        var style = GuitarProExportTests.Open(GuitarProExport.FromPhrase(phrase, "x", Tuning.Standard, 27)).ToPhrase(0).Steps[0].Notes[0].Style!;
        Assert.Equal((kind, shift), (style.Harmonic, style.HarmonicShift));
    }

    internal static float[] Note(HarmonicKind kind, int shift, int fret, Instrument tone)
    {
        var renderer = new WaveRenderer(2, tone);
        var style = kind == HarmonicKind.None ? null : new NoteStyle(HarmonicShift: shift, Harmonic: kind);
        renderer.PlayAt(0, new PlayedNote(Core.Model.Note.FrequencyOfMidi(Board.GetMidiAt(2, fret)), 2, 1500, style));
        renderer.ExtendTo(2);
        var x = new float[2 * WaveRenderer.SampleRate];
        new WaveStream(renderer, loop: false).Read(x);
        return x;
    }

    /// <summary>How strong one pitch is in the first second.</summary>
    internal static double At(float[] x, double midi)
    {
        var w = 2 * Math.PI * Core.Model.Note.FrequencyOfMidi((int)midi) / WaveRenderer.SampleRate;
        double re = 0, im = 0;
        for (var i = 2000; i < 42000; i++) { re += x[i] * Math.Cos(w * i); im += x[i] * Math.Sin(w * i); }
        return Math.Sqrt(re * re + im * im);
    }

    [Fact]
    public void A_natural_harmonic_at_fret_12_is_a_bell_not_the_fretted_note()
    {
        var open = Board.GetMidiAt(2, 0);
        var bell = Note(HarmonicKind.Natural, 0, 12, new CleanElectric());
        Assert.True(At(bell, open + 12) > At(bell, open) * 5); // the octave, with hardly anything of the open string
        Assert.True(At(bell, open) > 0);
    }

    [Theory]
    [InlineData(typeof(CleanElectric)), InlineData(typeof(SteelAcoustic)), InlineData(typeof(DistortionElectric)), InlineData(typeof(SynthLead))]
    public void A_pinch_chokes_the_note_and_a_semi_harmonic_lets_it_through(Type type)
    {
        var midi = Board.GetMidiAt(2, 5);
        double Own(HarmonicKind kind) => Note(kind, 24, 5, (Instrument)Activator.CreateInstance(type)!) is var x ? At(x, midi) / At(x, midi + 24) : 0;
        Assert.True(Own(HarmonicKind.Semi) > Own(HarmonicKind.Pinch) * 2);
        Assert.True(Own(HarmonicKind.Pinch) < 0.5);
        Assert.InRange(Own(HarmonicKind.Semi), 0.15, 12); // both are there
    }

    private static MainViewModel Editing(params PhraseStep[] steps)
    {
        var vm = new MainViewModel();
        vm.ImportPhrase(new Phrase(steps));
        vm.ModeIndex = (int)BuildMode.Phrase;
        vm.SelectStepCommand.Execute(0);
        return vm;
    }

    private static NoteStyle? Style(MainViewModel vm) => ((Phrase)vm.Current).Steps[0].Notes[0].Style;

    [Fact]
    public void The_editor_sets_one_kind_at_a_time_and_its_height()
    {
        var vm = Editing(Step(2, 5));
        vm.IsPinchHarmonic = true;
        Assert.Equal((HarmonicKind.Pinch, 24), (Style(vm)!.Harmonic, Style(vm)!.HarmonicShift));
        vm.IsSemiHarmonic = true;
        Assert.False(vm.IsPinchHarmonic);
        vm.SelectedHarmonicHeight = vm.HarmonicHeights[1];
        Assert.Equal((HarmonicKind.Semi, 19), (Style(vm)!.Harmonic, Style(vm)!.HarmonicShift));
        Assert.Equal("S.H.", ((Phrase)vm.Current).Steps[0].Marks);
        vm.IsNaturalHarmonic = true;
        Assert.Equal((HarmonicKind.Natural, 19), (Style(vm)!.Harmonic, Style(vm)!.HarmonicShift));
        Assert.False(vm.CanChooseHarmonicHeight);
        vm.IsDead = true;
        Assert.False(vm.HasHarmonic);
        vm.IsTapHarmonic = true;
        Assert.False(vm.IsDead);
        vm.IsTapHarmonic = false;
        Assert.False(vm.HasHarmonic);
    }

    [Fact]
    public void A_natural_harmonic_needs_a_fret_that_rings()
    {
        var vm = Editing(Step(2, 6));
        Assert.False(vm.CanNaturalHarmonic);
        vm.IsNaturalHarmonic = true;
        Assert.False(vm.HasHarmonic);
    }

    [Fact]
    public void A_text_tab_puts_harmonics_in_brackets()
    {
        var tab = TextTab.Write(new Phrase([Step(2, 12, new NoteStyle(Harmonic: HarmonicKind.Natural)), Step(2, 5, new NoteStyle(HarmonicShift: 24, Harmonic: HarmonicKind.Pinch))]), ["E", "A", "D", "G", "B", "E"]);
        Assert.Contains("<12>-[5]", tab);
    }
}
