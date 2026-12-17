using System.Runtime.InteropServices.JavaScript;
using Everpoint.App.Services;

namespace Everpoint.Browser.Services;

/// <summary>The Community catalogue over the browser's fetch (wwwroot/community.js).</summary>
internal static partial class CommunityServer
{
    private const string Module = "everpoint-community";

    public static Task LoadAsync() => JSHost.ImportAsync(Module, BrowserFiles.Fresh("../community.js"));

    public static Community Connect() => new(async (method, path, body) =>
    {
        var answer = await Send(method, path, body ?? "");
        var end = answer.IndexOf('\n');
        return (int.Parse(answer[..end]), answer[(end + 1)..]);
    });

    [JSImport("send", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.String>>]
    private static partial Task<string> Send(string method, string path, string body);
}
