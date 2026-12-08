using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Everpoint.App.ViewModels;
using Everpoint.App.Views;
using Everpoint.Core.Contracts;
using Everpoint.Core.Import;
using Everpoint.Core.Storage;

namespace Everpoint.App.Services;

public sealed class DialogService(Window owner, IElementRepository repository) : IDialogService
{
    public Task<string?> AskTitleAsync(string suggested) =>
        new LibraryWindow(new LibraryViewModel(repository, suggested)).ShowDialog<string?>(owner);

    public async Task<bool> ConfirmOverwriteAsync(string title) =>
        await new ConfirmWindow(string.Format(Localization.Strings.Save_OverwriteQuestion, title),
            Localization.Strings.Button_Overwrite).ShowDialog<bool?>(owner) == true;

    public Task<SavedConstruction?> ShowLibraryAsync() =>
        new LibraryWindow(new LibraryViewModel(repository)).ShowDialog<SavedConstruction?>(owner);

    public async Task<string?> PickGuitarProFileAsync()
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localization.Strings.Import_Title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Localization.Strings.Import_FileType) { Patterns = ["*.gp"] }],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public async Task<string?> PickExportFileAsync(string suggestedName, IReadOnlyList<string> formats)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localization.Strings.Export_Title,
            SuggestedFileName = suggestedName,
            DefaultExtension = formats[0],
            ShowOverwritePrompt = true,
            FileTypeChoices = formats.Select(f => new FilePickerFileType(f switch
            {
                "wav" => Localization.Strings.Export_Wav,
                "mid" => Localization.Strings.Export_Midi,
                _ => Localization.Strings.Export_Text,
            }) { Patterns = [$"*.{f}"] }).ToList(),
        });
        return file?.TryGetLocalPath();
    }

    public Task ShowAboutAsync() => new AboutWindow().ShowDialog(owner);

    public Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks) =>
        new TrackPickerWindow(songTitle, tracks).ShowDialog<int?>(owner);
}
