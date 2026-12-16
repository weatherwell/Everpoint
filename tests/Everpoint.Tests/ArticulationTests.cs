using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

public class ArticulationTests
{
    [Fact]
    public void Full_bend_reaches_a_whole_tone_and_holds()
    {
        var bend = new Articulation(BendSemitones: 2);
        Assert.Equal(0, bend.ShiftAt(0, 1));
        Assert.Equal(2, bend.ShiftAt(0.5, 1), 6);
        Assert.Equal(2, bend.ShiftAt(0.95, 1), 6);
        Assert.Equal("↑full", bend.Mark);
    }

    [Fact]
    public void Release_comes_back_down()
    {
        var bend = new Articulation(BendSemitones: 1, Release: true);
        Assert.Equal(1, bend.ShiftAt(0.3, 1), 6);
        Assert.Equal(0, bend.ShiftAt(0.95, 1), 6);
        Assert.Equal("↑½↓", bend.Mark);
    }

    [Fact]
    public void Vibrato_pushes_up_and_back_three_times_then_rests_at_the_note()
    {
        var v = new Articulation(Vibrato: true);
        var shifts = Enumerable.Range(0, 2000).Select(i => v.ShiftAt(i / 1000.0, 2.0)).ToList();
        Assert.True(shifts.Min() >= 0);                                   // never below the note
        Assert.Equal(0.5, shifts.Max(), 2);                               // about half a semitone up
        var peaks = shifts.Where((x, i) => i > 0 && i < shifts.Count - 1 && x > shifts[i - 1] && x >= shifts[i + 1] && x > 0.4).Count();
        Assert.Equal(3, peaks);                                           // three pushes
        Assert.Equal(0, shifts[^1]);                                      // back where it started
        Assert.Equal("~", v.Mark);
    }

    [Fact]
    public void Short_note_gets_fewer_pushes()
    {
        var v = new Articulation(Vibrato: true);
        var shifts = Enumerable.Range(0, 500).Select(i => v.ShiftAt(i / 1000.0, 0.45)).ToList();
        var peaks = shifts.Where((x, i) => i > 0 && i < shifts.Count - 1 && x > shifts[i - 1] && x >= shifts[i + 1] && x > 0.4).Count();
        Assert.Equal(1, peaks);
    }

    [Fact]
    public void Vibrato_on_a_bend_eases_off_below_the_bent_pitch()
    {
        var v = new Articulation(BendSemitones: 2, Vibrato: true);
        var shifts = Enumerable.Range(250, 1500).Select(i => v.ShiftAt(i / 1000.0, 2.0)).ToList();
        Assert.True(shifts.Max() <= 2 + 1e-9);
        Assert.InRange(shifts.Min(), 1.45, 1.55);
    }

    /// <summary>Estimates pitch with autocorrelation: the lag at which the wave best matches itself is one period.</summary>
    private static double PitchHz(short[] s, double from, double length)
    {
        const int rate = WaveRenderer.SampleRate;
        var a = (int)(from * rate);
        var n = (int)(length * rate);
        var bestLag = 0;
        var best = double.MinValue;
        for (var lag = rate / 600; lag <= rate / 100; lag++)
        {
            double sum = 0;
            for (var i = a; i < a + n; i++) sum += s[i] * (double)s[i + lag];
            if (sum > best) (best, bestLag) = (sum, lag);
        }
        return rate / (double)bestLag;
    }

    [Fact]
    public void Bent_note_really_sounds_a_tone_higher()
    {
        var r = new WaveRenderer(1, new CleanElectric());
        r.PlayTone(220, 1500, new Articulation(BendSemitones: 2));
        var s = r.ToSamples();
        var before = PitchHz(s, 0.002, 0.03);
        var after = PitchHz(s, 0.6, 0.4);
        Assert.InRange(after / 220, Math.Pow(2, 2 / 12.0) * 0.96, Math.Pow(2, 2 / 12.0) * 1.04); // ≈ 246.9 Hz
        Assert.True(after > before);
    }

    [Fact]
    public void Phrase_plays_the_technique_and_keeps_it_in_the_library()
    {
        var board = new Fretboard(fretCount: 24);
        var step = PhraseStep.Rest(NoteDuration.Half).Toggle(board, 3, 7) with { Technique = new Articulation(2, Release: true, Vibrato: true) };
        var phrase = new Phrase([step]);
        var player = new RecordingAudioPlayer();
        phrase.Play(player);
        Assert.Single(player.Tones);
        Assert.Contains("↑full↓ ~", phrase.Describe());

        var dir = Path.Combine(Path.GetTempPath(), "everpoint-bend-" + Guid.NewGuid());
        try
        {
            var repo = new JsonElementRepository(Path.Combine(dir, "library.json"));
            repo.Save(new SavedConstruction("Bend", phrase));
            var loaded = (Phrase)repo.LoadAll()[0].Element;
            Assert.Equal(new Articulation(2, true, true), loaded.Steps[0].Notes[0].Technique);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
