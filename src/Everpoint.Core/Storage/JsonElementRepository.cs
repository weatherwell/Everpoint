using System.Text.Json;
using System.Text.Json.Serialization;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Services;

namespace Everpoint.Core.Storage;

/// <summary>
/// Stores the library in a UTF-8 JSON file. Only the "recipe" is stored (root, type, extensions);
/// notes and fretboard positions are recalculated on load.
/// </summary>
public sealed class JsonElementRepository(string path) : IElementRepository
{
    public const int FormatVersion = 1;

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Everpoint", "library.json");

    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string FilePath { get; } = path;

    public IReadOnlyList<SavedConstruction> LoadAll()
    {
        if (!File.Exists(FilePath)) return [];
        try
        {
            var file = JsonSerializer.Deserialize<LibraryFile>(File.ReadAllText(FilePath), Options);
            return file?.Items ?? [];
        }
        catch (Exception ex) when (ex is JsonException or EverpointException or ArgumentException or NotSupportedException)
        {
            // Broken or hand-edited file: keep a copy for the user and start fresh.
            var backup = Path.ChangeExtension(FilePath, ".bak.json");
            File.Move(FilePath, backup, overwrite: true);
            Logger.Error($"Library file is corrupted, moved to {backup}", ex);
            throw new StorageException("The library file was damaged. A backup was saved and a new library was started.", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageException("Couldn't read the library", ex);
        }
    }

    public void Save(SavedConstruction item) => WriteAll([.. LoadAll(), item]);

    public void Delete(Guid id) => WriteAll(LoadAll().Where(i => i.Id != id).ToList());

    private void WriteAll(List<SavedConstruction> items)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            // Write to a temp file first so a crash mid-write can't destroy the library.
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new LibraryFile(FormatVersion, items), Options));
            File.Move(tmp, FilePath, overwrite: true);
            Logger.Info($"Library saved ({items.Count} items)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageException("Couldn't save the library", ex);
        }
    }

    private sealed record LibraryFile(int Version, List<SavedConstruction> Items);
}
