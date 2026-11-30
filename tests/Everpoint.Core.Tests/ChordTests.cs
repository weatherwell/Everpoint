using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;

namespace Everpoint.Core.Tests;

public class ChordTests
{
    [Fact]
    public void A_minor_triad()
    {
        var am = new Chord(9, ChordQuality.Minor);
        Assert.Equal("Am", am.Name);
        Assert.Equal([9, 0, 4], am.GetPitchClasses());
    }

    [Fact]
    public void Adding_seventh_builds_Am7()
    {
        var chord = new Chord(9, ChordQuality.Minor);
        chord.AddExtension(ChordExtension.Seventh);
        Assert.Equal("Am7", chord.Name);
        Assert.Equal([9, 0, 4, 7], chord.GetPitchClasses());
    }

    [Theory]
    [InlineData("maj7", ChordExtension.MajorSeventh)]
    [InlineData("M7", ChordExtension.MajorSeventh)]
    [InlineData("9", ChordExtension.Ninth)]
    public void Extension_can_be_added_by_symbol(string symbol, ChordExtension expected)
    {
        var chord = new Chord(0, ChordQuality.Major);
        chord.AddExtension(symbol);
        Assert.Equal([expected], chord.Extensions);
    }

    [Fact]
    public void Unknown_symbol_throws() =>
        Assert.Throws<ArgumentException>(() => new Chord(0, ChordQuality.Major).AddExtension("foo"));

    [Fact]
    public void Seventh_and_major_seventh_are_incompatible_and_rolled_back()
    {
        var chord = new Chord(0, ChordQuality.Major, ChordExtension.Seventh);
        Assert.Throws<IncompatibleExtensionException>(() => chord.AddExtension(ChordExtension.MajorSeventh));
        Assert.Equal([ChordExtension.Seventh], chord.Extensions);
        Assert.Equal("C7", chord.Name);
    }

    [Fact]
    public void Duplicate_extension_throws()
    {
        var chord = new Chord(0, ChordQuality.Major, ChordExtension.Ninth);
        Assert.Throws<IncompatibleExtensionException>(() => chord.AddExtension(ChordExtension.Ninth));
        Assert.Single(chord.Extensions);
    }

    [Fact]
    public void Ninth_is_labelled_9_not_2()
    {
        var chord = new Chord(0, ChordQuality.Major, ChordExtension.Ninth);
        Assert.Equal("9", chord.GetDegreeLabel(2));
        Assert.Equal("3", chord.GetDegreeLabel(4));
    }

    [Fact]
    public void Description_includes_moods()
    {
        var text = new Chord(9, ChordQuality.Minor, ChordExtension.Seventh).Describe();
        Assert.StartsWith("Am7: A, C, E, G. Mood: sad", text);
        Assert.Contains("7: bluesy", text);
    }

    [Fact]
    public void Plays_all_notes_together_in_ascending_order()
    {
        var player = new RecordingAudioPlayer();
        new Chord(9, ChordQuality.Minor, ChordExtension.Seventh).Play(player);
        var freqs = Assert.Single(player.Together);
        Assert.Equal(4, freqs.Count);
        Assert.Equal(440.0, freqs[0], 6);
        Assert.Equal(freqs.Order(), freqs);
        Assert.Empty(player.Tones);
    }
}
