using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.Controls;
using Everpoint.App.Localization;
using Everpoint.App.Services;

namespace Everpoint.App.Views;

/// <summary>
/// Publishing what is in the editor, signed in (the account's address is kept with the piece). Closes with the new
/// piece's id. Nothing is sent without the statement of rights.
/// </summary>
public partial class PublishPanel : DialogPanel
{
    private readonly Community? _community;
    private readonly Publishable? _piece;

    public PublishPanel() => InitializeComponent();

    public PublishPanel(Community community, Publishable? piece) : this()
    {
        (_community, _piece) = (community, piece);
        DialogTitle = Strings.Publish_Heading;
        EnterMovesOn(TitleBox, Composer, Author);
        TitleBox.Text = piece?.Title;
        SignedIn.Text = string.Format(Strings.Account_SignedInAs, community.Account?.Email);
        Send.IsEnabled = false;
        Rights.IsCheckedChanged += (_, _) => Send.IsEnabled = Rights.IsChecked == true && _piece?.Phrase is not null;
        if (piece is null) Say(Strings.Publish_Nothing);
        else if (piece.Phrase is null) Say(Strings.Publish_TooLong);
    }

    public override void OnShown() => TitleBox.Focus();

    private void Say(string? text) => (Wrong.Text, Wrong.IsVisible) = (text, text is not null);

    private async void OnSend(object? sender, RoutedEventArgs e)
    {
        if (_community is null || _piece?.Phrase is null || Rights.IsChecked != true) return;
        string title = TitleBox.Text ?? "", composer = Composer.Text ?? "";
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(composer))
        {
            Say(Strings.Community_Invalid);
            return;
        }
        Say(null);
        Send.IsEnabled = false;
        try { Close(await _community.PublishAsync(_piece, title, composer, Author.Text ?? "", hasRights: true)); }
        catch (CommunityException ex) { Say(ex.Message); }
        finally { Send.IsEnabled = Rights.IsChecked == true; }
    }

    private void OnPage(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page }) _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(MainView.Site, page));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
