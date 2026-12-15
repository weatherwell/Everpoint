using System.Text.Json.Serialization;
using Everpoint.Core.Model;

namespace Everpoint.Core.Storage;

/// <summary>An entry in the user's library. <see cref="Element"/> can be any MusicElement descendant.</summary>
public sealed class SavedConstruction
{
    public SavedConstruction(string title, MusicElement element) : this(title, element, DateTime.Now) { }

    [JsonConstructor]
    public SavedConstruction(string title, MusicElement element, DateTime createdAt)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Title can't be empty", nameof(title));
        Title = title.Trim();
        Element = element ?? throw new ArgumentNullException(nameof(element));
        CreatedAt = createdAt;
    }

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Title { get; }
    public DateTime CreatedAt { get; }
    public MusicElement Element { get; }

    /// <summary>
    /// An imported song: its own copy of the Guitar Pro file in the library's song folder (not the original,
    /// which may move or disappear), and the track shown. <see cref="Element"/> then holds that track as a phrase.
    /// </summary>
    public string? SongFile { get; init; }
    public int? Track { get; init; }

    /// <summary>
    /// The open strings (MIDI, lowest first) a phrase's frets are for, written when the user saves it. Null on a song:
    /// it was only imported, never saved by hand, so it opens just as its file has it.
    /// </summary>
    public IReadOnlyList<int>? Tuning { get; init; }
}
