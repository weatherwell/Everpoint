using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>The recorded guitar tones (sfizz). Rendering checks only run where the library and samples are installed.</summary>
public class SampledInstrumentTests
{
    private const string Map = """
        <control>
        default_path=ogg/
        <global>
        ampeg_release=0.05
        <master> lochan=1 hichan=1
        <group> group=1
        <region> key=40 sample=any_E2.ogg
        <master> lochan=2 hichan=2
        <group> group=1
        <region> key=40 sample=LowE_E2.ogg
        <master> lochan=7 hichan=7
        <group> group=6
        <region> key=64 sample=HighE_E4.ogg
        """;

    [Fact]
    public void A_string_map_keeps_only_that_strings_regions_and_widens_the_bend_range()
    {
        var lowE = SampledInstrument.StringMap(Map, 2);
        Assert.Contains("LowE_E2.ogg", lowE);
        Assert.DoesNotContain("any_E2.ogg", lowE);
        Assert.DoesNotContain("HighE_E4.ogg", lowE);
        Assert.DoesNotContain("lochan", lowE);
        Assert.Contains("default_path=ogg/", lowE);   // control and global stay
        Assert.Contains("bend_up=1200", lowE);

        Assert.Contains("HighE_E4.ogg", SampledInstrument.StringMap(Map, 7));
        Assert.Contains("any_E2.ogg", SampledInstrument.StringMap(Map, 1));
    }

    [Fact]
    public void Synthesised_tones_are_always_offered_first()
    {
        Assert.Equal(Instrument.All, Instrument.Available.Take(Instrument.All.Count));
    }

    [Fact]
    public void Recorded_tone_plays_each_string_and_stops_where_it_is_damped()
    {
        var tone = Instrument.Available.OfType<SampledInstrument>().FirstOrDefault();
        if (tone is null) return; // not installed on this machine

        int[] open = [40, 45, 50, 55, 59, 64];
        for (var s = 0; s < 6; s++)
        {
            var samples = tone.Pluck(Note.FrequencyOfMidi(open[s] + 3), new Random(1), null, 0.5, new PluckOptions(StopsAt: 0.5), s);
            Assert.InRange(samples.Length, WaveRenderer.SampleRate * 0.5, WaveRenderer.SampleRate * 0.6);
            Assert.True(samples.Max(Math.Abs) > 0.01f, $"string {s} is silent");
        }
        var ringing = tone.Pluck(Note.FrequencyOfMidi(52), new Random(1), null, 0.5, null, 2);
        Assert.True(ringing.Length >= WaveRenderer.SampleRate * 3); // let ring: the recording's tail
    }

    [Fact]
    public void A_map_without_string_channels_is_used_whole_for_every_string()
    {
        const string plain = "<global>\nampeg_release=0.4\n<group>\nlokey=35 hikey=38\n<region>\nsample=a.flac\n";
        var map = SampledInstrument.StringMap(plain, 4);
        Assert.Contains("sample=a.flac", map);
        Assert.Contains("bend_up=1200", map);
    }

    [Fact]
    public void Every_installed_recorded_tone_sounds()
    {
        foreach (var tone in Instrument.Available.OfType<SampledInstrument>())
        {
            var samples = tone.Pluck(Note.FrequencyOfMidi(52), new Random(1), null, 0.4, new PluckOptions(StopsAt: 0.4), 2);
            Assert.True(samples.Max(Math.Abs) > 0.01f, $"{tone.Name} is silent");
        }
    }
}
