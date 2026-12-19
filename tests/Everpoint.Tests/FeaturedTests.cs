using Everpoint.App.ViewModels;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

public class FeaturedTests
{
    public static TheoryData<string> Keys() => new(FeaturedCatalogue.Pieces.Select(p => p.Key));
    private static FeaturedPiece Piece(string key) => FeaturedCatalogue.Pieces.Single(p => p.Key == key);

    [Theory]
    [MemberData(nameof(Keys))]
    public void Every_piece_has_full_bars_and_texts_and_fits_the_neck(string key)
    {
        var piece = Piece(key);
        Assert.NotEmpty(piece.Title);
        Assert.NotEmpty(piece.By);
        var phrase = piece.Phrase; // throws when a bar in the middle doesn't add up
        Assert.Equal(piece.Tempo, phrase.Tempo);
        var bars = phrase.Bars?.Sum(b => b.Length) ?? phrase.BarCount * phrase.BarLength;
        Assert.Equal(bars, phrase.Length, 6);
        Assert.All(phrase.Steps.SelectMany(s => s.Notes), n => Assert.InRange(n.Fret, 0, 19)); // on the neck as it is shown at first
    }

    [Theory]
    [InlineData("OdeToJoy", "E E F G G F E D C C D E E D D")]
    [InlineData("FurElise", "E D# E D# E B D C A")]
    [InlineData("MinuetInG", "D G A B C D G G E C D E F# G G G C D C B A")]
    [InlineData("BourreeEMinor", "E F# G F# E D# E F# B C# D# E D C B A G F#")]
    [InlineData("MountainKing", "A B C D E C E D# B D# D A# D A B C D E C E A G E C E G")]
    [InlineData("Greensleeves", "A C D E F E D B G A B C A A G# A B G# E")]
    [InlineData("AmazingGrace", "D G B G B A G E D D G B G B A D")]
    [InlineData("Sakura", "A A B A A B A B C B A B A F")]
    public void The_melody_on_top_is_the_one_everybody_knows(string key, string notes)
    {
        var top = Piece(key).Phrase.Steps.Where(s => !s.IsRest).Select(s => NoteNames.ToName(s.Notes.MaxBy(n => n.Midi)!.PitchClass));
        Assert.Equal(notes, string.Join(" ", top.Take(notes.Split(' ').Length)));
    }

    [Fact]
    public void A_newcomer_sees_the_featured_pieces_first_and_nobody_can_delete_them()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ep-{Guid.NewGuid():N}.json");
        var repository = new JsonElementRepository(path);
        var library = new LibraryViewModel(repository);
        Assert.True(library.IsFeatured);
        Assert.Equal(FeaturedCatalogue.Pieces.Count, library.Items.Count);
        library.Selected = library.Items[0];
        Assert.False(library.CanDelete);
        Assert.IsType<Phrase>(library.Selected.Item.Element);

        repository.Save(new SavedConstruction("Mine", new Note("A")));
        library = new LibraryViewModel(repository);
        Assert.True(library.IsFeatured); // the first tab, always
        library.ShowFeaturedCommand.Execute(false);
        Assert.Equal("Mine", Assert.Single(library.Items).Title);
        library.ShowFeaturedCommand.Execute(true);
        Assert.Null(library.Selected);
        Assert.Equal(FeaturedCatalogue.Pieces.Count, library.Items.Count);

        Assert.False(new LibraryViewModel(repository, saveTitle: "X").IsFeatured); // saving: only one's own
        File.Delete(path);
    }

    [Fact]
    public void The_runs_stay_in_A_minor_and_never_strike_a_note_twice()
    {
        var notes = Piece("ScaleRuns").Phrase.Steps.Select(s => Assert.Single(s.Notes)).ToList();
        Assert.All(notes, n => Assert.Contains(n.PitchClass, new[] { 9, 11, 0, 2, 4, 5, 7 }));
        Assert.All(notes.Zip(notes.Skip(1)), p => Assert.NotEqual(p.First.Midi, p.Second.Midi));
        Assert.All(notes.Zip(notes.Skip(1)).Where(p => p.First.StringIndex == p.Second.StringIndex), p => Assert.InRange(Math.Abs(p.First.Fret - p.Second.Fret), 1, 5));
    }

    [Theory]
    [InlineData("OpenRoad", "C E G B", 0)]
    [InlineData("OpenRoad", "Fmaj7 F A C E", 3)]
    [InlineData("JazzInC", "Dm9 D F C E", 0)]
    [InlineData("JazzInC", "G13 G F B E", 1)]
    [InlineData("JazzInC", "A7♭13 A G C# F", 3)]
    [InlineData("FunkInE", "E9 E G# D F#", 0)]
    [InlineData("FunkInE", "A13 G C# F# A", 4)]
    public void The_chord_named_over_a_bar_is_the_one_in_it(string key, string chord, int bar)
    {
        var phrase = Piece(key).Phrase;
        var name = phrase.Bars![bar].Section;
        var names = chord.Split(' ');
        Assert.Equal(names[0], name);
        var (start, end) = (bar * phrase.Bars[0].Length, (bar + 1) * phrase.Bars[0].Length);
        var sounding = phrase.Steps.Zip(phrase.StepStarts()).Where(s => s.Second >= start - 1e-9 && s.Second < end - 1e-9)
            .SelectMany(s => s.First.Notes).Where(n => n.Style?.Dead != true).Select(n => NoteNames.ToName(n.PitchClass)).Distinct();
        Assert.Equal((key == "OpenRoad" && bar == 0 ? "C E G" : string.Join(' ', names.Skip(1))).Split(' ').Order(), sounding.Order());
    }

    [Fact]
    public void The_app_starts_with_a_piece_and_keeps_the_users_own_tone()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ep-{Guid.NewGuid():N}.json");
        var vm = new MainViewModel(preferences: new Everpoint.App.Services.PreferencesStore(path));
        var own = vm.Tones[3];
        vm.SelectedTone = own;
        vm.SetTuning(Tuning.Presets[1]); // Drop D
        vm.OpenStartPiece();
        Assert.True(vm.IsPhraseMode);
        Assert.Equal(FeaturedCatalogue.Start.Title, vm.SongTitle);
        Assert.Equal("DistortionElectric", ((Everpoint.Core.Sound.Instrument)vm.SelectedTone.Value).Id);
        Assert.Equal(Tuning.Standard.OpenStringsMidi, vm.Board.Tuning.OpenStringsMidi);
        Assert.True(vm.InvitesToPlay);
        vm.PlayCommand.Execute(null);
        Assert.False(vm.InvitesToPlay);

        vm.ClearPhraseCommand.Execute(null); // on to something of one's own
        Assert.Same(own, vm.SelectedTone);
        Assert.Equal(Tuning.Presets[1].OpenStringsMidi, vm.Board.Tuning.OpenStringsMidi);
    }
}
