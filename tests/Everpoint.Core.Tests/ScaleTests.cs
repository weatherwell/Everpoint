using Everpoint.Core.Model;

namespace Everpoint.Core.Tests;

public class ScaleTests
{
    [Fact]
    public void E_minor_pentatonic()
    {
        var s = new Scale(4, ScaleType.MinorPentatonic);
        Assert.Equal("E minor pentatonic", s.Name);
        Assert.Equal([4, 7, 9, 11, 2], s.GetPitchClasses());
        Assert.Equal("E minor pentatonic: E, G, A, B, D. Mood: blues, rock, a bit sad", s.Describe());
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void Every_scale_starts_on_root_and_has_unique_ascending_steps(ScaleType type)
    {
        var f = type.Formula();
        Assert.Equal(0, f[0]);
        Assert.Equal(f.Order().Distinct(), f);
        Assert.All(f, step => Assert.InRange(step, 0, 11));
    }

    public static TheoryData<ScaleType> AllTypes() => new(Enum.GetValues<ScaleType>());

    [Fact]
    public void Degree_labels()
    {
        var s = new Scale(4, ScaleType.MinorPentatonic);
        Assert.Equal(["1", "♭3", "4", "5", "♭7"], s.GetPitchClasses().Select(s.GetDegreeLabel));
    }

    [Fact]
    public void Lydian_raised_fourth_is_sharp_four()
    {
        var s = new Scale(5, ScaleType.Lydian);
        Assert.Equal("♯4", s.GetDegreeLabel(11));
    }

    [Fact]
    public void Plays_notes_one_by_one_up_to_the_octave()
    {
        var player = new RecordingAudioPlayer();
        new Scale(9, ScaleType.MinorPentatonic).Play(player);
        Assert.Equal(6, player.Tones.Count);
        Assert.Equal(440.0, player.Tones[0], 6);
        Assert.Equal(880.0, player.Tones[^1], 6);
        Assert.Empty(player.Together);
    }
}
