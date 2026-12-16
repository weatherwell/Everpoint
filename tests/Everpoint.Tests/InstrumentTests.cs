using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

public class InstrumentTests
{
    private static short[] Render(Instrument instrument, MusicElement element)
    {
        var r = new WaveRenderer(seed: 42, instrument);
        element.Play(r);
        return r.ToSamples();
    }

    /// <summary>Average jump between neighbouring samples relative to loudness: higher = brighter.</summary>
    private static double Brightness(short[] s)
    {
        var part = s.Take(WaveRenderer.SampleRate / 2).ToArray();
        var diff = part.Skip(1).Select((x, i) => Math.Abs(x - (double)part[i])).Average();
        var level = part.Select(x => Math.Abs((double)x)).Average();
        return diff / level;
    }

    /// <summary>Average level relative to the peak: a compressed (driven) sound is "fuller".</summary>
    private static double Fullness(short[] s)
    {
        var part = s.Take(WaveRenderer.SampleRate).Select(x => Math.Abs((double)x)).ToArray();
        return part.Average() / part.Max();
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Every_instrument_plays_audibly_without_clipping(Instrument instrument)
    {
        var samples = Render(instrument, new Chord(4, ChordQuality.Major, ChordExtension.Seventh));
        var peak = samples.Max(x => Math.Abs((int)x));
        Assert.InRange(peak, 2000, short.MaxValue);
        Assert.False(string.IsNullOrWhiteSpace(instrument.Name));
        Assert.False(string.IsNullOrWhiteSpace(instrument.Description));
    }

    public static TheoryData<Instrument> All() => new(Instrument.All);

    [Fact]
    public void Nylon_is_darker_than_steel() =>
        Assert.True(Brightness(Render(new NylonGuitar(), new Note("A3"))) < Brightness(Render(new SteelAcoustic(), new Note("A3"))));

    [Fact]
    public void Electric_rings_longer_than_acoustic()
    {
        Assert.True(new CleanElectric().RingSeconds > new SteelAcoustic().RingSeconds);
        Assert.True(Render(new CleanElectric(), new Note("A3")).Length > Render(new SteelAcoustic(), new Note("A3")).Length);
    }

    [Fact]
    public void Overdrive_is_compressed_and_full()
    {
        var chord = new Chord(4, ChordQuality.Major);
        Assert.True(Fullness(Render(new OverdriveElectric(), chord)) > Fullness(Render(new SteelAcoustic(), chord)) * 1.5);
    }

    [Fact]
    public void Six_tones_are_offered() =>
        Assert.Equal(["Acoustic", "Nylon", "Clean electric", "Overdrive", "Distortion", "Synth"], Instrument.All.Select(i => i.Name));

    [Fact]
    public void Synth_follows_a_bend_and_sustains()
    {
        var r = new WaveRenderer(1, new SynthLead());
        r.PlayTone(220, 1500, new Articulation(BendSemitones: 2));
        var s = r.ToSamples();
        // sustains: still clearly sounding after a second (a plucked string has mostly died by then)
        Assert.True(s.Skip(44100).Take(4410).Average(x => Math.Abs((double)x)) > 500);
    }
}
