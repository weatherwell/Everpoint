using System.Runtime.InteropServices.JavaScript;
using Avalonia;
using Everpoint.App.Services;

namespace Everpoint.Browser.Services;

/// <summary>The page's own video player for the guide's clips (wwwroot/clips.js).</summary>
internal sealed partial class ClipPlayer : IClipPlayer
{
    private const string Module = "everpoint-clips";

    public static Task LoadAsync() => JSHost.ImportAsync(Module, BrowserFiles.Fresh("../clips.js"));

    public void Place(int id, string source, Rect here, Rect window, bool shown) =>
        Put(id, source, here.X, here.Y, here.Width, here.Height, window.X, window.Y, window.Width, window.Height, shown);

    public void Remove(int id) => RemoveClip(id);

    [JSImport("place", Module)]
    private static partial void Put(int id, string src, double x, double y, double width, double height,
        double left, double top, double windowWidth, double windowHeight, bool shown);

    [JSImport("remove", Module)] private static partial void RemoveClip(int id);
}
