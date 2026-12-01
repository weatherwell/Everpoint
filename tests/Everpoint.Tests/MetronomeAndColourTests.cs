using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.Tests;

public class MetronomeAndColourTests
{
    [Theory]
    [InlineData(39)]
    [InlineData(221)]
    public void Tempo_outside_40_220_is_rejected(int bpm) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ClickTrackRenderer.Render(bpm));

    [Theory]
    [InlineData(60, 4)]
    [InlineData(120, 8)]
    [InlineData(40, 3)]   // clicks at 0, 1.5 and 3 s
    public void Clicks_land_on_the_beat(int bpm, int expectedClicks)
    {
        var wav = ClickTrackRenderer.Render(bpm, seconds: 4);
        var samples = Enumerable.Range(0, (wav.Length - 44) / 2).Select(i => BitConverter.ToInt16(wav, 44 + i * 2)).ToArray();

        // a click = a sample that is loud while the previous 10 ms were silent
        var onsets = 0;
        var quietFor = 1_000_000;
        foreach (var s in samples)
        {
            if (Math.Abs((int)s) > 1000) { if (quietFor > 441) onsets++; quietFor = 0; }
            else quietFor++;
        }
        Assert.Equal(expectedClicks, onsets);
    }

    [Fact]
    public void Even_click_track_has_no_accents()
    {
        static int Peak(byte[] wav, int fromMs) =>
            Enumerable.Range(44_100 * fromMs / 1000, 400).Max(i => Math.Abs((int)BitConverter.ToInt16(wav, 44 + i * 2)));
        var accented = ClickTrackRenderer.Render(60, seconds: 3, beatsPerBar: 3);
        var even = ClickTrackRenderer.Render(60, seconds: 3, beatsPerBar: 0);
        Assert.True(Peak(accented, 0) > Peak(accented, 1000));   // beat 1 louder
        Assert.Equal(Peak(even, 0), Peak(even, 1000));            // all the same
    }

    [Theory]
    [InlineData(120, 4, 88200)]   // one 4/4 bar at 120 BPM = 2 s
    [InlineData(60, 3, 132300)]   // one 3/4 bar at 60 = 3 s
    [InlineData(100, 0, 26460)]   // even clicks: one beat = 0.6 s
    public void Loop_is_one_bar(int bpm, int beats, int samples) =>
        Assert.Equal(samples, ClickTrackRenderer.RenderLoop(bpm, beats).Length);

    [Theory]
    [InlineData(0, DegreeRole.Root)]
    [InlineData(3, DegreeRole.Third)]
    [InlineData(4, DegreeRole.Third)]
    [InlineData(6, DegreeRole.Fifth)]
    [InlineData(7, DegreeRole.Fifth)]
    [InlineData(10, DegreeRole.Seventh)]
    [InlineData(11, DegreeRole.Seventh)]
    [InlineData(2, DegreeRole.Other)]
    [InlineData(14, DegreeRole.Other)]   // 9th
    public void Degree_roles(int semitones, DegreeRole expected) => Assert.Equal(expected, Degrees.Role(semitones));

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(5, 4)]
    [InlineData(6, 5)]
    [InlineData(7, 5)]
    [InlineData(9, 6)]
    [InlineData(10, 7)]
    [InlineData(14, 2)]   // 9th
    [InlineData(17, 4)]   // 11th
    public void Degree_numbers(int semitones, int degree) => Assert.Equal(degree, Degrees.Number(semitones));
}
