using Everpoint.Core.Storage;

namespace Everpoint.Core.Contracts;

/// <summary>Ability "can store constructions". Throws StorageException on I/O problems.</summary>
public interface IElementRepository
{
    IReadOnlyList<SavedConstruction> LoadAll();
    void Save(SavedConstruction item);
    void Delete(Guid id);

    /// <summary>Puts an item in place of the one with the same id (overwriting), keeping its place in the list.</summary>
    void Replace(SavedConstruction item)
    {
        Delete(item.Id);
        Save(item);
    }

    /// <summary>Copies a Guitar Pro file into the library; returns the copy's name for <see cref="SavedConstruction.SongFile"/>.</summary>
    string AddSong(string sourcePath) => throw new NotSupportedException();

    /// <summary>Full path of a song copy, or null if it is gone.</summary>
    string? SongPath(string songFile) => null;
}
