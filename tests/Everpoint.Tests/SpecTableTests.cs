using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;
using Everpoint.Core.Services;

namespace Everpoint.Tests;

/// <summary>
/// One test per row of table 2.3 in the explanatory note (T01 … T20).
/// Rows 21–22 (tray) are checked by hand.
/// </summary>
public class SpecTableTests : IDisposable
{
    private readonly Fretboard _board = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "everpoint-spec-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void T01_Note_A_is_root_9_and_440_Hz()
    {
        var a = new Note("A");
        Assert.Equal(9, a.Root);
        Assert.Equal(440.0, a.Frequency, 6);
    }

    [Fact]
    public void T02_Note_H_sharp_is_invalid() => Assert.Throws<InvalidNoteException>(() => new Note("H#"));

    [Fact]
    public void T03_Note_numbers_12_and_minus_1_are_invalid()
    {
        Assert.Throws<InvalidNoteException>(() => new Note(12));
        Assert.Throws<InvalidNoteException>(() => new Note(-1));
    }

    [Fact]
    public void T04_A_minor_is_Am_with_A_C_E()
    {
        var chord = new Chord(9, ChordQuality.Minor);
        Assert.Equal("Am", chord.Name);
        Assert.Equal(["A", "C", "E"], chord.GetPitchClasses().Select(NoteNames.ToName));
    }

    [Fact]
    public void T05_Am_plus_7_is_Am7_with_A_C_E_G()
    {
        var chord = new Chord(9, ChordQuality.Minor);
        chord.AddExtension("7");
        Assert.Equal("Am7", chord.Name);
        Assert.Equal(["A", "C", "E", "G"], chord.GetPitchClasses().Select(NoteNames.ToName));
    }

    [Fact]
    public void T06_Am7_plus_maj7_is_rejected_and_chord_stays_Am7()
    {
        var chord = new Chord(9, ChordQuality.Minor, ChordExtension.Seventh);
        Assert.Throws<IncompatibleExtensionException>(() => chord.AddExtension("maj7"));
        Assert.Equal("Am7", chord.Name);
    }

    [Fact]
    public void T07_Adding_7_twice_is_rejected()
    {
        var chord = new Chord(9, ChordQuality.Minor, ChordExtension.Seventh);
        Assert.Throws<IncompatibleExtensionException>(() => chord.AddExtension("7"));
        Assert.Equal("Am7", chord.Name);
    }

    [Fact]
    public void T08_C_major_scale_has_7_notes()
    {
        var scale = new Scale(0, ScaleType.Major);
        Assert.Equal(["C", "D", "E", "F", "G", "A", "B"], scale.GetPitchClasses().Select(NoteNames.ToName));
    }

    [Fact]
    public void T09_E_minor_pentatonic_notes_and_degrees()
    {
        var scale = new Scale(4, ScaleType.MinorPentatonic);
        Assert.Equal(["E", "G", "A", "B", "D"], scale.GetPitchClasses().Select(NoteNames.ToName));
        Assert.Equal(["1", "♭3", "4", "5", "♭7"], scale.GetPitchClasses().Select(scale.GetDegreeLabel));
    }

    [Fact]
    public void T10_Interval_A_perfect_fifth()
    {
        var interval = new Interval(9, 7);
        Assert.Equal("A – perfect fifth", interval.Name);
        Assert.Equal(["A", "E"], interval.GetPitchClasses().Select(NoteNames.ToName));
    }

    [Fact]
    public void T11_Interval_size_0_and_13_is_invalid()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Interval(9, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Interval(9, 13));
    }

    [Fact]
    public void T12_Am7_transposed_up_2_is_Bm7() =>
        Assert.Equal("Bm7", new Chord(9, ChordQuality.Minor, ChordExtension.Seventh).Transpose(2).Name);

    [Fact]
    public void T13_C_transposed_down_1_and_13_is_B()
    {
        Assert.Equal(11, new Note("C").Transpose(-1).Root);
        Assert.Equal(11, new Note("C").Transpose(-13).Root);
    }

    [Fact]
    public void T14_String_0_fret_5_is_A() => Assert.Equal(9, _board.GetNoteAt(0, 5));

    [Fact]
    public void T15_Boundary_frets()
    {
        Assert.Equal("E", NoteNames.ToName(_board.GetNoteAt(0, 0)));
        Assert.Equal("E", NoteNames.ToName(_board.GetNoteAt(0, 12)));
        Assert.Equal("G", NoteNames.ToName(_board.GetNoteAt(5, 15)));
    }

    [Fact]
    public void T16_Outside_the_board_is_rejected()
    {
        Assert.Throws<FretOutOfRangeException>(() => _board.GetNoteAt(0, 16));
        Assert.Throws<FretOutOfRangeException>(() => _board.GetNoteAt(6, 0));
    }

    [Fact]
    public void T17_Am_positions_are_only_A_C_E_and_A_is_degree_1()
    {
        var positions = new Chord(9, ChordQuality.Minor).GetPositions(_board);
        Assert.All(positions, p => Assert.Contains(NoteNames.ToName(p.PitchClass), new[] { "A", "C", "E" }));
        Assert.All(positions.Where(p => p.PitchClass == 9), p => Assert.Equal("1", p.Degree));
    }

    [Fact]
    public void T18_Saved_chord_and_scale_come_back_as_the_same_types()
    {
        var path = Path.Combine(_dir, "library.json");
        var repo = new JsonElementRepository(path);
        repo.Save(new SavedConstruction("Sad", new Chord(9, ChordQuality.Minor, ChordExtension.Seventh)));
        repo.Save(new SavedConstruction("Solo", new Scale(4, ScaleType.MinorPentatonic)));

        var loaded = new JsonElementRepository(path).LoadAll(); // a fresh instance = "after restart"

        Assert.IsType<Chord>(loaded[0].Element);
        Assert.IsType<Scale>(loaded[1].Element);
        Assert.Equal("Am7", loaded[0].Element.Name);
        Assert.Equal("E minor pentatonic", loaded[1].Element.Name);
    }

    [Fact]
    public void T19_Corrupted_library_is_backed_up_and_logged()
    {
        var log = Path.Combine(_dir, "Logger.txt");
        var previousLog = Logger.FilePath;
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "library.json");
        File.WriteAllText(path, "]]] not json");
        var repo = new JsonElementRepository(path);

        try
        {
            Logger.FilePath = log;
            Assert.Throws<StorageException>(() => repo.LoadAll());
        }
        finally
        {
            Logger.FilePath = previousLog;
        }

        Assert.True(File.Exists(Path.Combine(_dir, "library.bak.json")));
        Assert.Empty(repo.LoadAll());
        Assert.Contains("[ERROR] Library file is corrupted", File.ReadAllText(log));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void T20_Save_button_is_disabled_for_an_empty_title(string title)
    {
        var repository = new Core.Storage.JsonElementRepository(Path.Combine(Path.GetTempPath(), $"ep-{Guid.NewGuid():N}.json"));
        var dialog = new App.ViewModels.LibraryViewModel(repository, saveTitle: "Am7"); // Save: the library with a title field
        Assert.True(dialog.CanSave);
        dialog.Title = title;
        Assert.False(dialog.CanSave);
    }
}
