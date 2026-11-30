using Everpoint.Core.Contracts;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

public class PolymorphismTests
{
    private static List<MusicElement> Elements() =>
    [
        new Note("A"),
        new Interval(root: 9, semitones: 7),
        new Chord(9, ChordQuality.Minor),
        new Scale(4, ScaleType.MinorPentatonic),
    ];

    [Fact]
    public void One_loop_four_behaviours()
    {
        var descriptions = Elements().Select(e => e.Describe()).ToList();
        Assert.Equal("Note A4, 440 Hz", descriptions[0]);
        Assert.StartsWith("A – perfect fifth: A, E. Mood: fundamental", descriptions[1]);
        Assert.StartsWith("Am: A, C, E", descriptions[2]);
        Assert.StartsWith("E minor pentatonic: E, G, A, B, D", descriptions[3]);
    }

    [Fact]
    public void Every_element_is_playable_and_renderable()
    {
        foreach (var e in Elements())
        {
            Assert.IsAssignableFrom<IPlayable>(e);
            Assert.IsAssignableFrom<IFretboardRenderable>(e);
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-9)]
    [InlineData(15)]
    public void Transpose_by_semitones_keeps_type(int semitones)
    {
        foreach (var e in Elements())
        {
            var t = e.Transpose(semitones);
            Assert.IsType(e.GetType(), t);
            Assert.Equal(NoteNames.Mod12(e.Root + semitones), t.Root);
            Assert.NotEqual(e.Id, t.Id);
        }
    }

    [Fact]
    public void Transpose_wraps_around_the_octave() =>
        Assert.Equal("C", new Note("A").Transpose(-9).Name);

    [Fact]
    public void Transpose_to_new_root_note()
    {
        var chord = new Chord(9, ChordQuality.Minor, ChordExtension.Seventh);
        var moved = chord.Transpose(new Note("D"));
        Assert.Equal("Dm7", moved.Name);
        Assert.Equal("Am7", chord.Name); // original untouched
    }
}
