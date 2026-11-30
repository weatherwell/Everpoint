using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

namespace Everpoint.Core.Tests;

public class JsonElementRepositoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "everpoint-tests-" + Guid.NewGuid());
    private readonly JsonElementRepository _repo;

    public JsonElementRepositoryTests() => _repo = new JsonElementRepository(Path.Combine(_dir, "library.json"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Missing_file_means_empty_library() => Assert.Empty(_repo.LoadAll());

    [Fact]
    public void All_four_types_survive_a_round_trip()
    {
        MusicElement[] elements =
        [
            new Note(9, 3),
            new Interval(9, 7),
            new Chord(9, ChordQuality.Minor, ChordExtension.Seventh, ChordExtension.Ninth),
            new Scale(4, ScaleType.MinorPentatonic),
        ];
        foreach (var e in elements) _repo.Save(new SavedConstruction(e.Name, e));

        var loaded = _repo.LoadAll();

        Assert.Equal(4, loaded.Count);
        for (var i = 0; i < elements.Length; i++)
        {
            var (expected, actual) = (elements[i], loaded[i].Element);
            Assert.IsType(expected.GetType(), actual);   // the right descendant was created
            Assert.Equal(expected.Id, actual.Id);
            Assert.Equal(expected.Name, actual.Name);
            Assert.Equal(expected.GetPitchClasses(), actual.GetPitchClasses());
        }
        Assert.Equal(3, ((Note)loaded[0].Element).Octave);
    }

    [Fact]
    public void File_stores_only_the_recipe_with_a_type_tag()
    {
        _repo.Save(new SavedConstruction("Sad chord", new Chord(9, ChordQuality.Minor, ChordExtension.Seventh)));
        var json = File.ReadAllText(_repo.FilePath);

        Assert.Contains("\"$type\": \"chord\"", json);
        Assert.Contains("\"quality\": \"minor\"", json);
        Assert.Contains("\"seventh\"", json);
        Assert.Contains("\"title\": \"Sad chord\"", json);
        Assert.DoesNotContain("\"name\"", json);
    }

    [Fact]
    public void Delete_removes_only_that_item()
    {
        var a = new SavedConstruction("A", new Note(9));
        var b = new SavedConstruction("B", new Note(11));
        _repo.Save(a);
        _repo.Save(b);

        _repo.Delete(a.Id);

        Assert.Equal([b.Id], _repo.LoadAll().Select(i => i.Id));
    }

    [Fact]
    public void Corrupted_file_is_backed_up_and_reported()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(_repo.FilePath, "{ this is not json");

        Assert.Throws<StorageException>(() => _repo.LoadAll());
        Assert.True(File.Exists(Path.Combine(_dir, "library.bak.json")));
        Assert.Empty(_repo.LoadAll()); // starts fresh
    }

    [Fact]
    public void Invalid_chord_in_file_is_rejected()
    {
        _repo.Save(new SavedConstruction("ok", new Chord(0, ChordQuality.Major, ChordExtension.Seventh)));
        File.WriteAllText(_repo.FilePath, File.ReadAllText(_repo.FilePath).Replace("\"seventh\"", "\"seventh\", \"majorSeventh\""));

        var ex = Assert.Throws<StorageException>(() => _repo.LoadAll());
        Assert.IsType<IncompatibleExtensionException>(ex.InnerException);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_title_is_not_allowed(string title) =>
        Assert.Throws<ArgumentException>(() => new SavedConstruction(title, new Note(0)));
}
