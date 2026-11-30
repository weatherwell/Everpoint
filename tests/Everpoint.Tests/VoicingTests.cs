using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

public class VoicingTests
{
    private readonly Fretboard _board = new(fretCount: 24);

    /// <summary>"x02210" style, low E first.</summary>
    private Voicing Shape(string frets)
    {
        var v = Voicing.Empty;
        for (var s = 0; s < 6; s++)
            if (frets[s] != 'x') v = v.Toggle(_board, s, frets[s] - '0');
        return v;
    }

    [Theory]
    [InlineData("x02210", "Am")]
    [InlineData("320003", "G")]
    [InlineData("x32010", "C")]
    [InlineData("022100", "E")]
    [InlineData("x02010", "Am7")]
    [InlineData("x32000", "Cmaj7")]   // open B string adds the major seventh
    [InlineData("032010", "C/E")]     // E in the bass
    [InlineData("xx0232", "D")]
    public void Recognises_open_chords(string frets, string expected) => Assert.Equal(expected, Shape(frets).Name);

    [Fact]
    public void Unknown_cluster_is_named_by_its_notes()
    {
        var v = Shape("x0x1xx"); // A and G#: two notes are not a chord
        Assert.Null(v.RecognisedChord);
        Assert.Equal("A G#", v.Name);
    }

    [Fact]
    public void Toggle_replaces_on_the_same_string_and_removes_on_second_click()
    {
        var v = Voicing.Empty.Toggle(_board, 0, 3).Toggle(_board, 0, 5);
        Assert.Equal(5, Assert.Single(v.Notes).Fret);
        Assert.True(v.Toggle(_board, 0, 5).IsEmpty);
    }

    [Fact]
    public void Positions_are_exactly_the_fretted_places()
    {
        var am = Shape("x02210");
        var positions = am.GetPositions(_board);
        Assert.Equal(5, positions.Count);
        Assert.Contains(positions, p => p is { StringIndex: 1, Fret: 0, Degree: "1" });
        Assert.Contains(positions, p => p is { StringIndex: 4, Fret: 1, Degree: "♭3" });
    }

    [Fact]
    public void Strums_the_exact_pitches_from_the_lowest_string()
    {
        var player = new RecordingAudioPlayer();
        Shape("x02210").Play(player);
        var freqs = Assert.Single(player.Together);
        Assert.Equal(110.0, freqs[0], 3); // open A string = A2
        Assert.Equal(5, freqs.Count);
    }

    [Fact]
    public void Transpose_slides_the_shape()
    {
        var barreF = Shape("133211");
        Assert.Equal("F", barreF.Name);
        var g = barreF.Transpose(2);
        Assert.Equal("G", g.Name);
        Assert.Equal([3, 5, 5, 4, 3, 3], ((Voicing)g).Notes.Select(n => n.Fret));
    }

    [Fact]
    public void Two_notes_on_one_string_are_rejected() =>
        Assert.Throws<EverpointException>(() => new Voicing([new VoicingNote(0, 1, 41), new VoicingNote(0, 3, 43)]));

    [Fact]
    public void Am7_from_the_6th_string_shape_is_the_barre_chord()
    {
        var am7 = new Chord(9, ChordQuality.Minor, ChordExtension.Seventh);
        var v = Voicing.FromShape(_board, am7, new RootWindowShape(0));
        Assert.Equal([5, 7, 5, 5, 5, 5], v.Notes.Select(n => n.Fret));
        Assert.Equal("Am7", v.Name);
    }

    [Fact]
    public void C_from_the_5th_string_shape_is_the_A_shape_barre()
    {
        var v = Voicing.FromShape(_board, new Chord(0, ChordQuality.Major), new RootWindowShape(1));
        Assert.Equal("x-3-5-5-5-3", string.Join("-", Enumerable.Range(0, 6)
            .Select(s => v.Notes.FirstOrDefault(n => n.StringIndex == s)?.Fret.ToString() ?? "x")));
        Assert.Equal("C", v.Name);
    }

    [Fact]
    public void Voicing_survives_the_library()
    {
        var dir = Path.Combine(Path.GetTempPath(), "everpoint-voicing-" + Guid.NewGuid());
        try
        {
            var repo = new JsonElementRepository(Path.Combine(dir, "library.json"));
            repo.Save(new SavedConstruction("Sad", Shape("x02210")));
            var loaded = Assert.IsType<Voicing>(Assert.Single(repo.LoadAll()).Element);
            Assert.Equal("Am", loaded.Name);
            Assert.Equal([0, 2, 2, 1, 0], loaded.Notes.Select(n => n.Fret));
            Assert.Contains("\"$type\": \"voicing\"", File.ReadAllText(repo.FilePath));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
