using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Everpoint.App.Localization;
using Everpoint.App.ViewModels;
using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>
/// Tray icon (menu-bar icon on macOS). Minimising the main window hides it to the tray;
/// clicking the icon or "Open" brings it back. Menu: Open, Play current, Exit.
/// </summary>
public sealed class TrayService : IDisposable
{
    private readonly Window _window;
    private readonly IClassicDesktopStyleApplicationLifetime _lifetime;
    private readonly TrayIcon _icon;

    public TrayService(Application app, IClassicDesktopStyleApplicationLifetime lifetime, Window window)
    {
        _window = window;
        _lifetime = lifetime;

        var open = new NativeMenuItem(Strings.Tray_Open);
        open.Click += (_, _) => Restore();
        var play = new NativeMenuItem(Strings.Tray_Play);
        play.Click += (_, _) => (_window.DataContext as MainViewModel)?.PlayCommand.Execute(null);
        var exit = new NativeMenuItem(Strings.Tray_Exit);
        exit.Click += (_, _) => _lifetime.Shutdown();

        _icon = new TrayIcon
        {
            // macOS menu bar wants a black "template" image that the system recolours; others get the colour icon.
            Icon = new WindowIcon(AssetLoader.Open(new Uri(OperatingSystem.IsMacOS()
                ? "avares://Everpoint.App/Assets/tray-template.png"
                : "avares://Everpoint.App/Assets/tray.png"))),
            ToolTipText = Strings.Tray_Tooltip,
            Menu = [open, play, new NativeMenuItemSeparator(), exit],
            IsVisible = true,
        };
        if (OperatingSystem.IsMacOS()) MacOSProperties.SetIsTemplateIcon(_icon, true);
        _icon.Clicked += (_, _) => Restore(); // double-click on Windows, click on Linux

        TrayIcon.SetIcons(app, [_icon]);

        _window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty && _window.WindowState == WindowState.Minimized)
                HideToTray();
        };
    }

    public void HideToTray()
    {
        _window.Hide();
        Logger.Info("Hidden to tray");
    }

    public void Restore()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        Logger.Info("Restored from tray");
    }

    public void Dispose()
    {
        _icon.IsVisible = false;
        _icon.Dispose();
    }
}
