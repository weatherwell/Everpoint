using Avalonia;
using Everpoint.App.Services;
using Everpoint.Core.Services;

namespace Everpoint.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Logger.Error("Fatal error", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));

        AppSettings.Load().ApplyLanguage(); // before any window or text is created
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Also used by the visual designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
