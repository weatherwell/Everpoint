using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls.ApplicationLifetimes;
using Everpoint.App;
using Everpoint.App.ViewModels;
using Everpoint.App.Views;

[assembly: SupportedOSPlatform("browser")]

internal sealed partial class Program
{
    private static async Task Main(string[] args)
    {
        await Everpoint.Browser.Services.WebAudio.LoadAsync();
        App.Start = ShowView;
        await BuildAvaloniaApp().WithInterFont().StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>();

    private static void ShowView(App app)
    {
        if (app.ApplicationLifetime is not ISingleViewApplicationLifetime single) return;
        var view = new MainView();
        view.Attach(new MainViewModel(new Everpoint.Browser.Services.BrowserSound(), metronome: new Everpoint.Browser.Services.BrowserMetronome()),
            new Everpoint.Browser.Services.BrowserDialogs());
        single.MainView = view;
    }
}
