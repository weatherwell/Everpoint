using Everpoint.Core.Localization;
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
            throw new StorageException(CoreText.Error_LibraryDamaged, ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageException(CoreText.Error_LibraryRead, ex);
        }
    }

    public void Save(SavedConstruction item) => WriteAll([.. LoadAll(), item]);

    public void Replace(SavedConstruction item)
    {
        var items = LoadAll().ToList();
        var at = items.FindIndex(i => i.Id == item.Id);
        if (at < 0) items.Add(item);
        else
        {
            var old = items[at].SongFile;
            items[at] = item;
            WriteAll(items);
            if (old is not null && old != item.SongFile) ForgetSong(old, items);
            return;
        }
        WriteAll(items);
    }

    public void Delete(Guid id)
    {
        var items = LoadAll();
        var left = items.Where(i => i.Id != id).ToList();
        WriteAll(left);
        if (items.FirstOrDefault(i => i.Id == id)?.SongFile is { } song) ForgetSong(song, left);
    }

    /// <summary>Imported songs are copied here, next to the library file.</summary>
    public string SongsFolder => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(FilePath))!, "Songs");

    public string AddSong(string sourcePath)
    {
        try
        {
            Directory.CreateDirectory(SongsFolder);
            var name = $"{Guid.NewGuid():N}{Path.GetExtension(sourcePath)}";
            File.Copy(sourcePath, Path.Combine(SongsFolder, name));
            return name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new StorageException(CoreText.Error_LibrarySave, ex);
        }
    }

    public string? SongPath(string songFile)
    {
        var path = Path.Combine(SongsFolder, Path.GetFileName(songFile)); // only inside the folder
        return File.Exists(path) ? path : null;
    }

    /// <summary>Deletes a song copy nothing in the library points to any more.</summary>
    private void ForgetSong(string songFile, IEnumerable<SavedConstruction> left)
    {
        if (left.Any(i => i.SongFile == songFile) || SongPath(songFile) is not { } path) return;
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logger.Error("Couldn't delete a song copy", ex); }
    }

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
            throw new StorageException(CoreText.Error_LibrarySave, ex);
        }
    }

    private sealed record LibraryFile(int Version, List<SavedConstruction> Items);
}
