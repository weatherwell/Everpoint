using Everpoint.App.Localization;

namespace Everpoint.App.ViewModels;

/// <summary>The account: signed in with a code by email, kept in the browser; the first hundred to come back on three days are early supporters.</summary>
public partial class MainViewModel
{
    /// <summary>Accounts live on the site's server: none on the desktop.</summary>
    public bool HasAccounts => Community is not null;

    public bool IsSignedIn => Community?.Account is not null;
    public bool IsSignedOut => HasAccounts && !IsSignedIn;

    public string AccountEmail => Community?.Account?.Email ?? "";

    /// <summary>The round button's letter: the address's first.</summary>
    public string AccountInitial => AccountEmail.Length > 0 ? char.ToUpperInvariant(AccountEmail[0]).ToString() : "";

    public bool IsSupporter => Community?.Account?.Supporter is not null;
    public string SupporterText => Community?.Account?.Supporter is { } n ? string.Format(Strings.Account_Supporter, n) : "";

    /// <summary>Not a supporter yet: which day this is of the three.</summary>
    public string AccountDaysText => Community?.Account is { Supporter: null, Days: < 3 and var days } ? string.Format(Strings.Account_Days, days) : "";
    public bool ShowsAccountDays => AccountDaysText.Length > 0;

    public System.Windows.Input.ICommand SignInCommand => _signInCommand ??= new RelayCommand(async () =>
    {
        if (_dialogs is null || !await _dialogs.ShowSignInAsync()) return;
        // the sign-in itself is the first day: ask once more, in case it was the third
        if (await Community!.RefreshAccountAsync() is { } number) await _dialogs.ShowSupporterAsync(number);
    });
    private System.Windows.Input.ICommand? _signInCommand;

    public System.Windows.Input.ICommand SignOutCommand => _signOutCommand ??= new RelayCommand(async () =>
    {
        if (Community is not null) await Community.SignOutAsync();
    });
    private System.Windows.Input.ICommand? _signOutCommand;

    /// <summary>At start: the account kept from last time, then the server counts the day.</summary>
    public async Task StartAccountAsync()
    {
        if (Community is null) return;
        Community.LoadAccount();
        OnAccountChanged(this, EventArgs.Empty);
        if (await Community.RefreshAccountAsync() is { } number && _dialogs is not null) await _dialogs.ShowSupporterAsync(number);
    }

    private void OnAccountChanged(object? sender, EventArgs e)
    {
        foreach (var name in new[] { nameof(HasAccounts), nameof(IsSignedIn), nameof(IsSignedOut), nameof(AccountEmail), nameof(AccountInitial),
                     nameof(IsSupporter), nameof(SupporterText), nameof(AccountDaysText), nameof(ShowsAccountDays) })
            OnPropertyChanged(name);
    }
}
