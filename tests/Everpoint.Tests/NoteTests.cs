using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

public class NoteTests
{
    [Theory]
    [InlineData("C", 0)]
    [InlineData("F#", 6)]
    [InlineData("Gb", 6)]
    [InlineData("B♭", 10)]
    [InlineData("a", 9)]
    [InlineData("Cb", 11)]
    public void Parses_note_names(string name, int expected) => Assert.Equal(expected, NoteNames.Parse(name));

    [Theory]
    [InlineData("H")]
    [InlineData("X")]
    [InlineData("")]
    [InlineData("C#x")]
    public void Unknown_names_throw(string name) => Assert.Throws<InvalidNoteException>(() => new Note(name));

    [Theory]
    [InlineData(-1)]
    [InlineData(12)]
    public void Pitch_class_out_of_range_throws(int pc) => Assert.Throws<InvalidNoteException>(() => new Note(pc));

    [Fact]
    public void A4_is_440_Hz() => Assert.Equal(440.0, new Note("A").Frequency, 6);

    [Fact]
    public void Middle_C_frequency() => Assert.Equal(261.63, new Note("C4").Frequency, 2);

    [Fact]
    public void Octave_can_be_given_in_name()
    {
        var n = new Note("C#3");
        Assert.Equal(1, n.Root);
        Assert.Equal(3, n.Octave);
    }

    [Fact]
    public void Name_and_description()
    {
        var n = new Note("A");
        Assert.Equal("A", n.Name);
        Assert.Equal("Note A4, 440 Hz", n.Describe());
    }

    [Fact]
    public void Description_uses_a_dot_whatever_the_system_language()
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("ru-RU");
            Assert.Equal("Note C4, 261.63 Hz", new Note("C4").Describe());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void Plays_one_tone()
    {
        var player = new RecordingAudioPlayer();
        new Note("A").Play(player);
        Assert.Equal([440.0], player.Tones);
    }
}
