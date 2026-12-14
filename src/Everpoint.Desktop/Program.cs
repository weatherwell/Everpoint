using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Everpoint.App.Services;
using Everpoint.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Everpoint.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Logger.Error("Fatal error", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));

        AppSettings.Load().ApplyLanguage(); // before any window or text is created
        App.Start = OpenWindow;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static void OpenWindow(App app)
    {
        if (app.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        // Everything the app needs comes from the DI container (see Services/Composition.cs)
        var services = Composition.Build();
        var window = services.GetRequiredService<MainWindow>();
        desktop.MainWindow = window;
        var tray = ActivatorUtilities.CreateInstance<TrayService>(services, app, desktop, window);
        desktop.Exit += (_, _) =>
        {
            tray.Dispose();
            services.Dispose(); // disposes the sound, metronome and audio device
            Logger.Info("Application closed");
        };
    }

    // Also used by the visual designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
