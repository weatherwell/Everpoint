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
}
