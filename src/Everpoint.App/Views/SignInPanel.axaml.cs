using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.Controls;
using Everpoint.App.Localization;
using Everpoint.App.Services;

namespace Everpoint.App.Views;

/// <summary>Signing in with a code sent by email; closes with true once signed in.</summary>
public partial class SignInPanel : DialogPanel
{
    private readonly Community? _community;
    private string? _sentTo;

    public SignInPanel() => InitializeComponent();

    public SignInPanel(Community community) : this()
    {
        _community = community;
        DialogTitle = Strings.Account_Heading;
    }

    public override void OnShown() => Email.Focus();

    private void Say(string? text) => (Wrong.Text, Wrong.IsVisible) = (text, text is not null);

    private async void OnSend(object? sender, RoutedEventArgs e)
    {
        if (_community is null) return;
        var email = (Email.Text ?? "").Trim();
        if (!email.Contains('@'))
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
            if (Confirm.IsVisible)
            {
                await _community.SignInAsync(email, Code.Text ?? "");
                Close(true);
                return;
            }
            if (_sentTo != email) await _community.SendCodeAsync(email);
            _sentTo = email;
            ShowConfirm(true);
        });
    }

    private void ShowConfirm(bool confirm)
    {
        Confirm.IsVisible = confirm;
        Fields.IsVisible = !confirm;
        CloseButton.Content = confirm ? Strings.Button_Back : Strings.Button_Cancel;
        Send.Content = confirm ? Strings.Account_SignIn : Strings.Publish_GetCode;
        if (!confirm) return;
        SentTo.Text = string.Format(Strings.Account_CodeSent, _sentTo);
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
        finally { Send.IsEnabled = true; }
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
