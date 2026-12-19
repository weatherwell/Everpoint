using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.Controls;
using Everpoint.App.Localization;
using Everpoint.App.Services;

namespace Everpoint.App.Views;

/// <summary>Publishing what is in the editor. Closes with the new piece's id. Nothing is sent without the statement of rights.</summary>
public partial class PublishPanel : DialogPanel
{
    private readonly Community? _community;
    private readonly Publishable? _piece;

    public PublishPanel() => InitializeComponent();

    public PublishPanel(Community community, Publishable? piece) : this()
    {
        (_community, _piece) = (community, piece);
        DialogTitle = Strings.Publish_Heading;
        EnterMovesOn(TitleBox, Composer, Author, Email);
        TitleBox.Text = piece?.Title;
        // signed in: the account's address, no code
        if (community.Account is { } account)
        {
            EmailLabel.IsVisible = Email.IsVisible = false;
            (SignedIn.Text, SignedIn.IsVisible) = (string.Format(Strings.Account_SignedInAs, account.Email), true);
            Email.Text = account.Email;
            Send.Content = Strings.Community_Publish;
        }
        Send.IsEnabled = false;
        Rights.IsCheckedChanged += (_, _) => Send.IsEnabled = Rights.IsChecked == true && _piece?.Phrase is not null;
        if (piece is null) Say(Strings.Publish_Nothing);
        else if (piece.Phrase is null) Say(Strings.Publish_TooLong);
    }

    public override void OnShown() => TitleBox.Focus();

    private void Say(string? text) => (Wrong.Text, Wrong.IsVisible) = (text, text is not null);

    /// <summary>First the fields, then the code sent to the address.</summary>
    private async void OnSend(object? sender, RoutedEventArgs e)
    {
        if (_community is null || _piece?.Phrase is null || Rights.IsChecked != true) return;
        string title = TitleBox.Text ?? "", composer = Composer.Text ?? "", email = Email.Text ?? "";
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(composer) || !email.Contains('@'))
        {
            Say(Strings.Community_Invalid);
            return;
        }
        if (Confirm.IsVisible && (Code.Text ?? "").Trim().Length != 6)
        {
            Say(Strings.Community_WrongCode);
            return;
        }
        await TryAsync(async () =>
        {
            if (Confirm.IsVisible || _community.Account is not null)
            {
                Close(await _community.PublishAsync(_piece, title, composer, Author.Text ?? "", email, Code.Text ?? "", hasRights: true));
                return;
            }
            // back and forth with the same address: the code already sent still works
            if (_sentTo != email.Trim()) await _community.SendCodeAsync(email);
            _sentTo = email.Trim();
            ShowConfirm(true);
        });
    }

    private string? _sentTo;

    private void ShowConfirm(bool confirm)
    {
        Confirm.IsVisible = confirm;
        Fields.IsVisible = !confirm;
        CloseButton.Content = confirm ? Strings.Button_Back : Strings.Button_Cancel;
        Send.Content = confirm ? Strings.Community_Publish : Strings.Publish_GetCode;
        if (!confirm) return;
        SentTo.Text = string.Format(Strings.Publish_CodeSent, _sentTo);
        Code.Text = "";
        Code.Focus();
    }

    private async void OnSendAgain(object? sender, RoutedEventArgs e) => await TryAsync(async () =>
    {
        await _community!.SendCodeAsync(_sentTo!);
        Say(Strings.Publish_SentAgain);
    });

    private async Task TryAsync(Func<Task> work)
    {
        Say(null);
        Send.IsEnabled = false;
        try { await work(); }
        catch (CommunityException ex) { Say(ex.Message); }
        finally { Send.IsEnabled = Rights.IsChecked == true; }
    }

    private void OnPage(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page }) _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(MainView.Site, page));
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        if (!Confirm.IsVisible) Close();
        else
        {
            Say(null);
            ShowConfirm(false);
        }
    }
}
