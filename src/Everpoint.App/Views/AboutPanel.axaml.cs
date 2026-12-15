using System.Diagnostics;
using System.Reflection;
using Everpoint.App.Controls;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.Localization;
using Everpoint.Core.Services;

namespace Everpoint.App.Views;

/// <summary>Name, version, thanks, and the licences of the libraries shipped with the app.</summary>
public partial class AboutPanel : DialogPanel
{
    public AboutPanel()
    {
        InitializeComponent();
        DialogTitle = Strings.About_Menu;
        DataContext = this;
    }

    /// <summary>ThirdPartyNotices.txt lies next to the app (copied there by the build).</summary>
    public static string NoticesPath { get; } = Path.Combine(AppContext.BaseDirectory, "ThirdPartyNotices.txt");

    /// <summary>In the browser they are a page of the site instead.</summary>
    public static Uri? NoticesPage { get; set; }

    public bool HasNotices => NoticesPage is not null || File.Exists(NoticesPath);

    public string LibrariesText => OperatingSystem.IsBrowser() ? Strings.About_LibrariesWeb : Strings.About_Libraries;

    public string VersionText
    {
        get
        {
            var version = typeof(AboutPanel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
            return string.Format(Strings.About_Version, version.Split('+')[0]); // without the commit hash
        }
    }

    private void OnLicenses(object? sender, RoutedEventArgs e)
    {
        if (NoticesPage is { } page)
        {
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(page); // in a new tab
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(NoticesPath) { UseShellExecute = true }); // the system's text viewer
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Logger.Error("Could not open the licences", ex);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
