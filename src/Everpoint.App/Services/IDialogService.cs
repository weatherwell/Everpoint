using Everpoint.Core.Import;
using Everpoint.Core.Storage;

namespace Everpoint.App.Services;

/// <summary>Lets view models open windows without knowing about them.</summary>
public interface IDialogService
{
    /// <summary>Asks for a title. Returns null if the user cancelled.</summary>
    Task<string?> AskTitleAsync(string suggested);

    /// <summary>Shows the library. Returns the item the user chose to open, or null.</summary>
    Task<SavedConstruction?> ShowLibraryAsync();

    /// <summary>File picker for Guitar Pro files. Returns a local path or null.</summary>
    Task<string?> PickGuitarProFileAsync();

    /// <summary>Lets the user choose one of the tracks. Returns its index or null.</summary>
    Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks);

    /// <summary>Name, version, thanks and third-party licences.</summary>
    Task ShowAboutAsync();
}
