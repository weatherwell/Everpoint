using System.Text.RegularExpressions;

namespace Everpoint.App.Services;

/// <summary>Finds the video in what the user pasted.</summary>
public static partial class YouTubeLink
{
    /// <summary>The video's id from any usual kind of link (watch, share, shorts, embed, YouTube Music); null if there is none.</summary>
    public static string? VideoId(string? text)
    {
        text = text?.Trim() ?? "";
        if (Id().IsMatch(text)) return text;
        if (!Uri.TryCreate(text.Contains("://") ? text : "https://" + text, UriKind.Absolute, out var link) || link.Scheme is not ("https" or "http")) return null;
        var host = link.Host.ToLowerInvariant();
        var path = link.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? id = null;
        if (host is "youtu.be" or "www.youtu.be") id = path.FirstOrDefault();
        else if (host is "youtube.com" or "youtube-nocookie.com" || host.EndsWith(".youtube.com") || host.EndsWith(".youtube-nocookie.com"))
            id = path is ["shorts" or "embed" or "live" or "v", var inPath, ..] ? inPath
                : link.Query.TrimStart('?').Split('&').FirstOrDefault(q => q.StartsWith("v="))?[2..];
        return id is not null && Id().IsMatch(id) ? id : null;
    }

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
    private static partial Regex Id();
}
