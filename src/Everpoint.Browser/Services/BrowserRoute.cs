using System.Runtime.InteropServices.JavaScript;

namespace Everpoint.Browser.Services;

/// <summary>The page's address for each section and topic (wwwroot/route.js).</summary>
internal static partial class BrowserRoute
{
    private const string Module = "everpoint-route";

    public static Task LoadAsync() => JSHost.ImportAsync(Module, BrowserFiles.Fresh("../route.js"));

    [JSImport("push", Module)] public static partial void Push(string path, string title);
    [JSImport("replace", Module)] public static partial void Replace(string path, string title);
    [JSImport("path", Module)] public static partial string Path();
    [JSImport("listen", Module)] public static partial void Listen([JSMarshalAs<JSType.Function<JSType.String>>] Action<string> changed);
    [JSImport("fullScreen", Module)] public static partial void FullScreen(bool on);
    [JSImport("listenFullScreen", Module)] public static partial void ListenFullScreen([JSMarshalAs<JSType.Function<JSType.Boolean>>] Action<bool> changed);
}
