using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Everpoint.App.Services;
using Everpoint.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Everpoint.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        // Last line of defence: log anything unexpected on the UI thread and keep the app running.
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            Logger.Error("Unhandled UI error", args.Exception);
            args.Handled = true;
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Everything the app needs comes from the DI container (see Services/Composition.cs)
            var services = Composition.Build();
            var window = services.GetRequiredService<MainWindow>();
            desktop.MainWindow = window;
            var tray = ActivatorUtilities.CreateInstance<TrayService>(services, this, desktop, window);
            desktop.Exit += (_, _) =>
            {
                tray.Dispose();
                services.Dispose(); // disposes the sound, metronome and audio device
                Logger.Info("Application closed");
            };
        }

        Logger.Info("Application started");
        base.OnFrameworkInitializationCompleted();
    }
}
