using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>What makes the synthesised strings sound like strings: in tune, dying away slowly, never cut off; harmonics that scream.</summary>
public class ToneTests
{
    private static float[] Note(Instrument tone, int midi, double hold, NoteStyle? style = null)
    {
        var renderer = new WaveRenderer(2, tone);
        renderer.PlayAt(0, new PlayedNote(Core.Model.Note.FrequencyOfMidi(midi), 2, (int)(hold * 1000), style));
        renderer.ExtendTo(hold + 0.5);
        var x = new float[(int)((hold + 0.5) * 44100)];
        new WaveStream(renderer, loop: false).Read(x);
        return x;
    }

    private static double Loud(float[] x, double from, double to) =>
        Math.Sqrt(x[(int)(from * 44100)..(int)(to * 44100)].Average(v => (double)v * v));

    /// <summary>How strong one frequency is.</summary>
    private static double At(float[] x, double hz, double from = 0.2, double seconds = 0.5)
    {
        int start = (int)(from * 44100), count = (int)(seconds * 44100);
        double re = 0, im = 0;
        for (var i = 0; i < count; i++)
        {
            var w = (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / count)) * x[start + i];
            re += w * Math.Cos(2 * Math.PI * hz * i / 44100);
            im += w * Math.Sin(2 * Math.PI * hz * i / 44100);
        }
        return Math.Sqrt(re * re + im * im) / count;
    }

    [Theory]
    [InlineData(40), InlineData(64), InlineData(76), InlineData(88)]
    public void Strings_are_in_tune_all_over_the_neck(int midi)
    {
        var x = Note(new CleanElectric(), midi, 1);
        var hz = Core.Model.Note.FrequencyOfMidi(midi);
        // the strongest of many slightly different pitches is within 2 cents of the right one
        var best = Enumerable.Range(-30, 61).MaxBy(cents => At(x, hz * Math.Pow(2, cents / 1200.0), 0.1, 0.8));
        Assert.InRange(best, -2, 2);
    }

    [Fact]
    public void A_high_note_still_sings_after_a_second()
    {
        foreach (var tone in new Instrument[] { new SteelAcoustic(), new CleanElectric(), new OverdriveElectric(), new DistortionElectric() })
        {
            var x = Note(tone, 76, 1.5);
            Assert.True(Loud(x, 1, 1.1) > Loud(x, 0.02, 0.12) * 0.04, tone.Name);
        }
    }

    [Fact]
    public void A_note_ends_softly_but_soon()
    {
        var x = Note(new SteelAcoustic(), 57, 0.5);
        var held = Loud(x, 0.45, 0.5);
        Assert.InRange(Loud(x, 0.51, 0.53) / held, 0.4, 0.95); // a finger lifted, not a cut
        Assert.True(Loud(x, 0.65, 0.75) < held * 0.05);
    }

    [Theory]
    [InlineData(typeof(OverdriveElectric)), InlineData(typeof(DistortionElectric))]
    public void An_artificial_harmonic_screams_through_a_driven_amp(Type type)
    {
        var tone = (Instrument)Activator.CreateInstance(type)!;
        var plain = Note(tone, 55, 1.5);
        var squeal = Note(tone, 55, 1.5, new NoteStyle(HarmonicShift: 24));
        var hz = Core.Model.Note.FrequencyOfMidi(79);
        Assert.True(Loud(squeal, 0.05, 0.5) > Loud(plain, 0.05, 0.5) * 0.6);      // as loud as a fretted note
        Assert.True(Loud(squeal, 1, 1.4) > Loud(squeal, 0.05, 0.5) * 0.4);         // and held
        Assert.True(At(squeal, hz) > At(squeal, hz / 4) * 3);                      // two octaves up, not the fretted note…
        Assert.True(At(squeal, hz / 4) > At(squeal, hz) * 0.003);                  // …which still growls under it
        Assert.True(At(squeal, hz * 2) + At(squeal, hz * 3) > At(squeal, hz) * 0.1); // rich, not a whistle
    }

    [Fact]
    public void Distortion_is_fuller_than_overdrive()
    {
        double Crest(float[] x) => x.Skip(4410).Take(30000).Max(Math.Abs) / Loud(x, 0.1, 0.7);
        Assert.True(Crest(Note(new DistortionElectric(), 45, 1)) < Crest(Note(new CleanElectric(), 45, 1)) * 0.8);
        Assert.True(Loud(Note(new DistortionElectric(), 45, 2), 1.5, 1.9) > Loud(Note(new OverdriveElectric(), 45, 2), 1.5, 1.9));
    }
}
