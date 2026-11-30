using Everpoint.Core.Model;

namespace Everpoint.Tests;

public class IntervalTests
{
    [Fact]
    public void Perfect_fifth_from_A()
    {
        var i = new Interval(9, 7);
        Assert.Equal("A – perfect fifth", i.Name);
        Assert.Equal([9, 4], i.GetPitchClasses());
        Assert.Equal("A – perfect fifth: A, E. Mood: fundamental and powerful, the backbone of heavy music", i.Describe());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    public void Semitones_out_of_range_throw(int semitones) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new Interval(0, semitones));

    [Fact]
    public void Octave_is_a_single_pitch_class() => Assert.Equal([0], new Interval(0, 12).GetPitchClasses());

    [Fact]
    public void Plays_notes_one_by_one_then_together()
    {
        var player = new RecordingAudioPlayer();
        new Interval(9, 12).Play(player);
        Assert.Equal(2, player.Tones.Count);
        Assert.Equal(440.0, player.Tones[0], 6);
        Assert.Equal(880.0, player.Tones[1], 6);
        Assert.Single(player.Together);
    }
}
