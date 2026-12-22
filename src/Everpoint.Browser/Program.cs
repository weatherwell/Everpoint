using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Everpoint.App;
using Everpoint.App.ViewModels;
using Everpoint.App.Services;
using Everpoint.App.Views;
using Everpoint.Browser.Services;
using Everpoint.Core.Storage;

[assembly: SupportedOSPlatform("browser")]

internal sealed partial class Program
{
    private static async Task Main(string[] args)
    {
        await Task.WhenAll(WebAudio.LoadAsync(), YouTubePlayer.LoadAsync(), ClipPlayer.LoadAsync(), CommunityServer.LoadAsync(), BrowserRoute.LoadAsync());
        await BrowserFiles.StartAsync(Path.GetDirectoryName(JsonElementRepository.DefaultPath)!);
        AppSettings.Load().ApplyLanguage(); // before any text is created
        MainView.Site = new Uri(args[0]);
        AboutPanel.NoticesPage = new Uri(new Uri(args[0]), "licenses.txt"); // the page's address comes from main.js
        App.Start = ShowView;
        await BuildAvaloniaApp().WithInterFont().StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .With(new FontManagerOptions
        {
            DefaultFamilyName = "fonts:Inter#Inter",
            // signs Inter has no glyph for (♭, ⚙, ♪ …); on the desktop the system fonts fill them in
            FontFallbacks = [new FontFallback { FontFamily = new FontFamily("avares://Everpoint.Browser/Assets/Fonts#DejaVu Sans") }],
        });

    private static void ShowView(App app)
    {
        if (app.ApplicationLifetime is not ISingleViewApplicationLifetime single) return;
        var view = new MainView();
        var library = new JsonElementRepository(JsonElementRepository.DefaultPath);
        var preferences = new PreferencesStore();
        var vm = new MainViewModel(new BrowserSound(), library, new BrowserMetronome(), preferences, new YouTubePlayer()) { Community = CommunityServer.Connect() };
        vm.RestartRequested += (_, _) =>
        {
            preferences.Flush();
            BrowserFiles.Restart(); // a page reload starts the app in the chosen language
        };
        MainView.Route = (BrowserRoute.Path(), BrowserRoute.Push, BrowserRoute.Replace);
        view.Attach(vm, new DialogService(view.Overlays, library, BrowserFiles.DownloadAsync, BrowserFiles.PickAsync, vm.Community));
        Everpoint.App.Controls.ClipView.Player = new ClipPlayer();
        single.MainView = view;
        BrowserRoute.Listen(path => Avalonia.Threading.Dispatcher.UIThread.Post(() => view.ShowRoute(path)));
        MainView.FullScreen = BrowserRoute.FullScreen;
        BrowserRoute.ListenFullScreen(on => Avalonia.Threading.Dispatcher.UIThread.Post(() => view.FullScreenChanged(on)));
    }
}
