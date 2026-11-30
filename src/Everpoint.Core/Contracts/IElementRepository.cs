using Everpoint.Core.Storage;

namespace Everpoint.Core.Contracts;

/// <summary>Ability "can store constructions". Throws StorageException on I/O problems.</summary>
public interface IElementRepository
{
    IReadOnlyList<SavedConstruction> LoadAll();
    void Save(SavedConstruction item);
    void Delete(Guid id);
}
