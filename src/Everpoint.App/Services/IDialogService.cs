using Everpoint.Core.Import;
using Everpoint.Core.Storage;

namespace Everpoint.App.Services;

/// <summary>Lets view models open windows without knowing about them.</summary>
public interface IDialogService
{
    /// <summary>The library with a title field under it. Returns the title to save under, or null if cancelled.</summary>
    Task<string?> AskTitleAsync(string suggested);

    /// <summary>Where to export to: a file name and one of the formats offered ("wav", "mid", "gp", "txt"); null if cancelled.</summary>
    Task<string?> PickExportFileAsync(string suggestedName, IReadOnlyList<string> formats) => Task.FromResult<string?>(null);

    /// <summary>After the export was written to the path given by <see cref="PickExportFileAsync"/> (the browser downloads it).</summary>
    Task FinishExportAsync(string path) => Task.CompletedTask;

    /// <summary>A link to copy (its part after the site's address; null = there is none) and what to know about it.</summary>
    Task ShowShareAsync(string? link, string message) => Task.CompletedTask;

    /// <summary>"Something called … is already in the library — overwrite it?"</summary>
    Task<bool> ConfirmOverwriteAsync(string title) => Task.FromResult(true);

    /// <summary>Shows the library. Returns the item the user chose to open, or null.</summary>
    Task<SavedConstruction?> ShowLibraryAsync();

    /// <summary>The same with the Community tab, where <paramref name="current"/> can be published (null = the editor is empty).</summary>
    Task<SavedConstruction?> ShowLibraryAsync(Publishable? current) => ShowLibraryAsync();

    /// <summary>File picker for Guitar Pro files. Returns a local path or null.</summary>
    Task<string?> PickGuitarProFileAsync();

    /// <summary>Lets the user choose one of the tracks. Returns its index or null.</summary>
    Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks);

    /// <summary>A link to the song's recording on YouTube. Returns the video's id or null.</summary>
    Task<string?> AskVideoAsync(string songTitle) => Task.FromResult<string?>(null);

    /// <summary>Signing in with a code by email; true once signed in.</summary>
    Task<bool> ShowSignInAsync() => Task.FromResult(false);

    /// <summary>"You're an early supporter", with the number.</summary>
    Task ShowSupporterAsync(int number) => Task.CompletedTask;

    /// <summary>Name, version, thanks and third-party licences.</summary>
    Task ShowAboutAsync();
}
