using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Everpoint.App.Controls;
using Everpoint.App.Localization;

namespace Everpoint.App.Views;

/// <summary>The link to a phrase with a button that copies it, or why there is none.</summary>
public partial class SharePanel : DialogPanel
{
    public SharePanel() => InitializeComponent();

    public SharePanel(string? link, string message) : this()
    {
        DialogTitle = Strings.Share_Title;
        Message.Text = message;
        Link.Text = link;
        LinkBox.IsVisible = Copy.IsVisible = link is not null;
    }

    public override void OnShown() => Copy.Focus();

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(Link.Text);
            Copy.Content = Strings.Share_Copied;
        }
        catch (Exception ex)
        {
            Core.Services.Logger.Warn($"The link can't be copied: {ex.Message}");
            Link.SelectAll(); // the user can still take it by hand
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
