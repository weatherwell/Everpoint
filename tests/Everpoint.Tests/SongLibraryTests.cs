using Everpoint.Core.Model;
using Everpoint.Core.Storage;
using Xunit;

namespace Everpoint.Tests;

public class SongLibraryTests
{
    [Fact]
    public void An_imported_song_is_copied_in_and_its_copy_goes_when_the_entry_is_deleted()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ep-{Guid.NewGuid():N}");
        var repo = new JsonElementRepository(Path.Combine(dir, "library.json"));
        var original = Path.Combine(dir, "song.gp");
        Directory.CreateDirectory(dir);
        File.WriteAllText(original, "not really a song");

        var copy = repo.AddSong(original);
        File.Delete(original);                                  // the original can vanish
        var item = new SavedConstruction("Band – Song", Phrase.Empty) { SongFile = copy, Track = 2 };
        repo.Save(item);

        var loaded = Assert.Single(repo.LoadAll());
        Assert.Equal(2, loaded.Track);
        Assert.NotNull(repo.SongPath(loaded.SongFile!));

        repo.Replace(new SavedConstruction("Band – Song", Phrase.Empty) { Id = item.Id, SongFile = copy, Track = 1 });
        Assert.Equal(1, Assert.Single(repo.LoadAll()).Track); // overwritten in place, copy kept
        Assert.NotNull(repo.SongPath(copy));

        repo.Delete(item.Id);
        Assert.Null(repo.SongPath(copy));
        Directory.Delete(dir, true);
    }
}
