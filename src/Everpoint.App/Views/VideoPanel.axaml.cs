using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Everpoint.App.Controls;
using Everpoint.App.Services;

namespace Everpoint.App.Views;

/// <summary>Asks for a link to the song's recording on YouTube. Closes with the video's id.</summary>
public partial class VideoPanel : DialogPanel
{
    private readonly string _song = "";

    public VideoPanel() => InitializeComponent();

    public VideoPanel(string song) : this()
    {
        DialogTitle = Localization.Strings.Video_Title;
        _song = song;
    }

    public override void OnShown() => Link.Focus();

    private void OnLinkChanged(object? sender, TextChangedEventArgs e) => Wrong.IsVisible = false;

    private async void OnPaste(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard && await clipboard.TryGetTextAsync() is { Length: > 0 } text) Link.Text = text.Trim();
        }
        catch (Exception ex)
        {
            Core.Services.Logger.Warn($"The clipboard can't be read: {ex.Message}"); // the browser asked and the user said no
        }
        Link.Focus();
    }

    private void OnFind(object? sender, RoutedEventArgs e) =>
        Open(new Uri("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(_song.Replace(" – ", " "))));

    private void OnPage(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page }) Open(new Uri(MainView.Site, page));
    }

    private void Open(Uri page) => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(page);

    private void OnAdd(object? sender, RoutedEventArgs e)
    {
        if (YouTubeLink.VideoId(Link.Text) is { } id) Close(id);
        else Wrong.IsVisible = true;
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
