using Everpoint.Core.Services;
using Everpoint.Core.Sound;
using Xunit;

namespace Everpoint.Tests;

public class PalmMuteTests
{
    private static double Rms(float[] s, double from, double to)
    {
        int a = (int)(from * WaveRenderer.SampleRate), b = Math.Min(s.Length, (int)(to * WaveRenderer.SampleRate));
        if (b <= a) return 0;
        var sum = 0.0;
        for (var i = a; i < b; i++) sum += s[i] * s[i];
        return Math.Sqrt(sum / (b - a));
    }

    [Theory]
    [InlineData(typeof(CleanElectric))]
    [InlineData(typeof(OverdriveElectric))]
    [InlineData(typeof(SteelAcoustic))]
    [InlineData(typeof(SynthLead))]
    public void A_palm_muted_note_dies_away_quickly_instead_of_ringing(Type type)
    {
        var tone = (Instrument)Activator.CreateInstance(type)!;
        var open = tone.Pluck(82.4, new Random(1));
        var muted = tone.Pluck(82.4, new Random(1), options: new PluckOptions(0.9, 0.3, 0.975, Muted: true));
        // the attack is still there…
        Assert.True(Rms(muted, 0, 0.05) > 0.3 * Rms(open, 0, 0.05));
        // …but a quarter of a second later it is nearly gone, while the open string still rings
        Assert.True(Rms(muted, 0.25, 0.4) < 0.15 * Rms(open, 0.25, 0.4));
        Assert.True(muted.Length < open.Length);
    }
}

public class LongNoteTests
{
    [Fact]
    public void A_note_held_over_the_bar_line_keeps_sounding_past_the_usual_ring_time()
    {
        var tone = new Everpoint.Core.Sound.OverdriveElectric();
        var held = tone.Pluck(110, new Random(1), null, 5.0, new Everpoint.Core.Sound.PluckOptions(StopsAt: 5.0));
        Assert.True(held.Length >= 5.0 * Everpoint.Core.Services.WaveRenderer.SampleRate);
        var at = (int)(4.0 * Everpoint.Core.Services.WaveRenderer.SampleRate);
        Assert.Contains(held.Skip(at).Take(4410), s => Math.Abs(s) > 1e-4); // still audible after 4 s
    }
}
