using Everpoint.App.Services;
using Everpoint.Core.Import;
using Everpoint.Core.Storage;

namespace Everpoint.Browser.Services;

/// <summary>Dialogs in the browser: not there yet (the desktop opens windows; here they will be overlays).</summary>
public sealed class BrowserDialogs : IDialogService
{
    public Task<string?> AskTitleAsync(string suggested) => Task.FromResult<string?>(null);
    public Task<SavedConstruction?> ShowLibraryAsync() => Task.FromResult<SavedConstruction?>(null);
    public Task<string?> PickGuitarProFileAsync() => Task.FromResult<string?>(null);
    public Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks) => Task.FromResult<int?>(null);
    public Task ShowAboutAsync() => Task.CompletedTask;
}
