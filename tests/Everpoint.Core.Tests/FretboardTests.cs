using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;

namespace Everpoint.Core.Tests;

public class FretboardTests
{
    private readonly Fretboard _board = new();

    [Fact]
    public void Standard_board_is_6_strings_by_15_frets()
    {
        Assert.Equal(6, _board.StringCount);
        Assert.Equal(15, _board.FretCount);
    }

    [Theory]
    [InlineData(0, 0, "E")]
    [InlineData(0, 5, "A")]
    [InlineData(1, 0, "A")]
    [InlineData(4, 1, "C")]
    [InlineData(5, 12, "E")]
    public void Note_at_position(int stringIndex, int fret, string expected) =>
        Assert.Equal(NoteNames.Parse(expected), _board.GetNoteAt(stringIndex, fret));

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(6, 0)]
    [InlineData(0, -1)]
    [InlineData(0, 16)]
    public void Out_of_range_throws(int stringIndex, int fret) =>
        Assert.Throws<FretOutOfRangeException>(() => _board.GetNoteAt(stringIndex, fret));

    [Fact]
    public void Every_pitch_class_appears_on_every_string()
    {
        // 16 positions per string (0..15) cover every pitch class at least once.
        for (var pc = 0; pc < 12; pc++)
            Assert.Equal(6, _board.FindPositions(pc).Select(p => p.StringIndex).Distinct().Count());
    }

    [Fact]
    public void Low_E_string_has_E_at_0_and_12()
    {
        var frets = _board.FindPositions(NoteNames.Parse("E")).Where(p => p.StringIndex == 0).Select(p => p.Fret);
        Assert.Equal([0, 12], frets);
    }

    [Fact]
    public void Element_positions_carry_degree_labels()
    {
        var am = new Chord(9, ChordQuality.Minor);
        var positions = am.GetPositions(_board);
        Assert.All(positions, p => Assert.Contains(p.PitchClass, am.GetPitchClasses()));
        Assert.Contains(positions, p => p is { StringIndex: 1, Fret: 0, Degree: "1" });   // open A
        Assert.Contains(positions, p => p is { StringIndex: 4, Fret: 1, Degree: "♭3" });  // C on B string
    }
}
