using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Everpoint.Core.Services;

namespace Everpoint.App;

public partial class App : Application
{
    /// <summary>
    /// What the platform does once Avalonia is ready: the desktop opens its window (and the tray icon), the browser
    /// shows the view in the page. Set by the platform's Program before the app starts.
    /// </summary>
    public static Action<App>? Start { get; set; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // the menus' and dialogs' dark glass takes the colour theme's tint (sea blue, a touch of pink in the corner)
        if (Resources["DialogBrush"] is Avalonia.Media.LinearGradientBrush dialog)
            Controls.ColorTheme.Track(dialog, "#1E3644", "#132029", "#12171F", "#2A1A2C");
        Controls.Popovers.Animate();
        Controls.ColorTheme.Prepare(this); // the styles' brushes ready to follow a colour theme, before anything uses them
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Last line of defence: log anything unexpected on the UI thread and keep the app running.
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            Logger.Error("Unhandled UI error", args.Exception);
            args.Handled = true;
        };

        Start?.Invoke(this);

        Logger.Info("Application started");
        base.OnFrameworkInitializationCompleted();
    }
}
