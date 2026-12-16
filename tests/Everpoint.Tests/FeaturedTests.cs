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
        Assert.All(phrase.Steps.SelectMany(s => s.Notes), n => Assert.InRange(n.Fret, 0, 15)); // on the neck even at its shortest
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
        Assert.False(library.IsFeatured);
        Assert.Equal("Mine", Assert.Single(library.Items).Title);
        library.ShowFeaturedCommand.Execute(true);
        Assert.Null(library.Selected);
        Assert.Equal(FeaturedCatalogue.Pieces.Count, library.Items.Count);

        Assert.False(new LibraryViewModel(repository, saveTitle: "X").IsFeatured); // saving: only one's own
        File.Delete(path);
    }
}
