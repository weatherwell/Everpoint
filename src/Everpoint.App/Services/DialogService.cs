using Avalonia.Platform.Storage;
using Everpoint.App.ViewModels;
using Everpoint.App.Views;
using Everpoint.Core.Contracts;
using Everpoint.Core.Import;
using Everpoint.Core.Storage;

namespace Everpoint.App.Services;

/// <param name="download">
/// Browser: hands a finished export to the browser as a download (name, contents). Null on the desktop, where the
/// file is written where the user chose in the save dialog.
/// </param>
public sealed class DialogService(IDialogHost host, IElementRepository repository, Func<string, byte[], Task>? download = null)
    : IDialogService
{
    public async Task<string?> AskTitleAsync(string suggested) =>
        await host.ShowAsync(new LibraryPanel(new LibraryViewModel(repository, suggested))) as string;

    public async Task<bool> ConfirmOverwriteAsync(string title) =>
        await host.ShowAsync(new ConfirmPanel(string.Format(Localization.Strings.Save_OverwriteQuestion, title),
            Localization.Strings.Button_Overwrite)) is true;

    public async Task<SavedConstruction?> ShowLibraryAsync() =>
        await host.ShowAsync(new LibraryPanel(new LibraryViewModel(repository))) as SavedConstruction;

    public async Task<string?> PickGuitarProFileAsync()
    {
        if (host.TopLevel is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localization.Strings.Import_Title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Localization.Strings.Import_FileType) { Patterns = ["*.gp"] }],
        });
        if (files.Count == 0) return null;
        if (files[0].TryGetLocalPath() is { } local) return local;
        // the browser gives the file's contents, not a path: put them where the importer can open them
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "everpoint-import")).FullName;
        var path = Path.Combine(folder, Path.GetFileName(files[0].Name));
        await using (var source = await files[0].OpenReadAsync())
        await using (var target = File.Create(path))
            await source.CopyToAsync(target);
        return path;
    }

    public async Task<string?> PickExportFileAsync(string suggestedName, IReadOnlyList<string> formats)
    {
        if (download is not null)
        {
            if (await host.ShowAsync(new ExportPanel(suggestedName, formats)) is not string format) return null;
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "everpoint-export")).FullName;
            return Path.Combine(folder, $"{suggestedName}.{format}");
        }
        if (host.TopLevel is not { } top) return null;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localization.Strings.Export_Title,
            SuggestedFileName = suggestedName,
            DefaultExtension = formats[0],
            ShowOverwritePrompt = true,
            FileTypeChoices = formats.Select(f => new FilePickerFileType(ExportPanel.Label(f)) { Patterns = [$"*.{f}"] }).ToList(),
        });
        return file?.TryGetLocalPath();
    }

    public async Task FinishExportAsync(string path)
    {
        if (download is null) return;
        await download(Path.GetFileName(path), await File.ReadAllBytesAsync(path));
        File.Delete(path);
    }

    public Task ShowAboutAsync() => host.ShowAsync(new AboutPanel());

    public async Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks) =>
        await host.ShowAsync(new TrackPickerPanel(songTitle, tracks)) as int?;
}
