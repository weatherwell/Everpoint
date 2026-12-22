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
/// <param name="community">The catalogue of what people publish; null = the library has no such tab.</param>
/// <param name="pick">
/// Browser: lets the user choose a file with the given extension (name, contents; null = cancelled). Null on the
/// desktop, which has its own open dialog.
/// </param>
public sealed class DialogService(IDialogHost host, IElementRepository repository, Func<string, byte[], Task>? download = null,
    Func<string, Task<(string Name, byte[] Contents)?>>? pick = null, Community? community = null)
    : IDialogService
{
    public async Task<string?> AskTitleAsync(string suggested) =>
        await host.ShowAsync(new LibraryPanel(new LibraryViewModel(repository, suggested))) as string;

    public async Task<bool> ConfirmOverwriteAsync(string title) =>
        await host.ShowAsync(new ConfirmPanel(string.Format(Localization.Strings.Save_OverwriteQuestion, title),
            Localization.Strings.Button_Overwrite)) is true;

    public Task<SavedConstruction?> ShowLibraryAsync() => ShowLibraryAsync(null);

    public async Task<SavedConstruction?> ShowLibraryAsync(Publishable? current)
    {
        for (var again = false; ; again = true)
        {
            var library = new LibraryViewModel(repository, community: community);
            if (community is not null) library.SignIn = async () => await host.ShowAsync(new SignInPanel(community)) is true;
            if (again) library.ShowCommunity(); // back from publishing or reporting
            var answer = await host.ShowAsync(new LibraryPanel(library));
            if (community is null || answer is not CommunityRequest request) return answer as SavedConstruction;
            if (request.Report is { } track) await host.ShowAsync(new ReportPanel(community, track));
            // publishing needs an account: signing in first, then the form
            else if ((community.Account is not null || await host.ShowAsync(new SignInPanel(community)) is true)
                     && await host.ShowAsync(new PublishPanel(community, current)) is string id)
                await ShowShareAsync(Community.LinkPrefix + id, Localization.Strings.Community_Published);
        }
    }

    public async Task<bool> ShowSignInAsync() => community is not null && await host.ShowAsync(new SignInPanel(community)) is true;

    public async Task ShowSupporterAsync(int number) => await host.ShowAsync(new SupporterPanel(number));

    public async Task<string?> PickGuitarProFileAsync()
    {
        if (pick is not null)
        {
            if (await pick(string.Join(",", GuitarProFile.Extensions)) is not var (name, contents)) return null;
            // the browser gives the file's contents, not a path: put them where the importer can open them
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "everpoint-import")).FullName;
            var path = Path.Combine(folder, Path.GetFileName(name));
            await File.WriteAllBytesAsync(path, contents);
            return path;
        }
        if (host.TopLevel is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localization.Strings.Import_Title,
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Localization.Strings.Import_FileType) { Patterns = [.. GuitarProFile.Extensions.Select(e => "*" + e)] }],
        });
        if (files.Count == 0) return null;
        return files[0].TryGetLocalPath();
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

    public async Task<string?> AskVideoAsync(string songTitle) => await host.ShowAsync(new VideoPanel(songTitle)) as string;

    public Task ShowShareAsync(string? link, string message) =>
        host.ShowAsync(new SharePanel(link is null ? null : new Uri(MainView.Site, "./").GetLeftPart(UriPartial.Path) + link, message));

    public Task ShowAboutAsync() => host.ShowAsync(new AboutPanel());

    public async Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks) =>
        await host.ShowAsync(new TrackPickerPanel(songTitle, tracks)) as int?;
}
