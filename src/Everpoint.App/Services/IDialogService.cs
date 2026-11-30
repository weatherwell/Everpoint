using Everpoint.Core.Storage;

namespace Everpoint.App.Services;

/// <summary>Lets view models open windows without knowing about them.</summary>
public interface IDialogService
{
    /// <summary>Asks for a title. Returns null if the user cancelled.</summary>
    Task<string?> AskTitleAsync(string suggested);

    /// <summary>Shows the library. Returns the item the user chose to open, or null.</summary>
    Task<SavedConstruction?> ShowLibraryAsync();
}
