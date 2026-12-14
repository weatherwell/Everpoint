using System.Diagnostics;
using System.Reflection;
using Everpoint.App.Controls;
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

    public bool HasNotices => !OperatingSystem.IsBrowser() && File.Exists(NoticesPath);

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
