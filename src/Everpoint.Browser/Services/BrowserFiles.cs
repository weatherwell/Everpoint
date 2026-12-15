using System.IO.Compression;
using System.Runtime.InteropServices.JavaScript;
using Everpoint.Core.Services;

namespace Everpoint.Browser.Services;

/// <summary>
/// The app keeps its files (library.json, imported songs, settings.json) in a folder, as on the desktop. In the
/// browser that folder lives in memory, so it is copied to localStorage: restored on start, and every change written
/// back within a second.
/// </summary>
internal static partial class BrowserFiles
{
    private const string Module = "everpoint-files";
    private static readonly Dictionary<string, (long Length, DateTime Written)> Seen = [];
    private static string _folder = "";
    private static Timer? _timer;

    /// <summary>
    /// A script's address with this build's number: a browser that kept the script of an earlier build must not run it
    /// with this one.
    /// </summary>
    public static string Fresh(string script) => $"{script}?v={typeof(BrowserFiles).Module.ModuleVersionId:N}";

    public static async Task StartAsync(string folder)
    {
        await JSHost.ImportAsync(Module, Fresh("../files.js"));
        _folder = folder;
        Directory.CreateDirectory(folder);
        foreach (var name in Keys())
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Unpack(Read(name)));
            Seen[name] = Stamp(path);
        }
        _timer = new Timer(_ => Sync(), null, 1000, 1000);
    }

    /// <summary>Copies what changed in the folder to localStorage, and forgets what was deleted.</summary>
    public static void Sync()
    {
        try
        {
            var now = Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(_folder, p).Replace('\\', '/'))
                .Where(n => !n.EndsWith(".tmp") && !n.EndsWith(".txt")) // half-written files, the log
                .ToHashSet();
            foreach (var name in now)
            {
                var path = Path.Combine(_folder, name);
                var stamp = Stamp(path);
                if (Seen.TryGetValue(name, out var was) && was == stamp) continue;
                if (Write(name, Pack(File.ReadAllBytes(path)))) Seen[name] = stamp;
                else Logger.Error($"Browser storage is full: {name} was not kept");
            }
            foreach (var gone in Seen.Keys.Where(n => !now.Contains(n)).ToList())
            {
                Remove(gone);
                Seen.Remove(gone);
            }
        }
        catch (IOException ex) { Logger.Error("Browser storage sync failed", ex); }
    }

    // A browser keeps about 5 MB for a site and a song in the library takes more than one as plain text: compressed, some 20 times less
    private const string Packed = "gz:";

    private static string Pack(byte[] contents)
    {
        if (contents.Length < 4096) return Convert.ToBase64String(contents); // settings.json: main.js reads it as it is
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.Fastest)) gzip.Write(contents);
        return Packed + Convert.ToBase64String(packed.ToArray());
    }

    /// <summary>What <see cref="Pack"/> made, or plain base64 as earlier versions kept it.</summary>
    private static byte[] Unpack(string kept)
    {
        if (!kept.StartsWith(Packed, StringComparison.Ordinal)) return Convert.FromBase64String(kept);
        using var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(kept[Packed.Length..])), CompressionMode.Decompress);
        using var contents = new MemoryStream();
        gzip.CopyTo(contents);
        return contents.ToArray();
    }

    private static (long, DateTime) Stamp(string path)
    {
        var info = new FileInfo(path);
        return (info.Length, info.LastWriteTimeUtc);
    }

    public static Task DownloadAsync(string name, byte[] contents)
    {
        Download(name, contents);
        return Task.CompletedTask;
    }

    /// <summary>Lets the user choose a file; null when they change their mind.</summary>
    public static async Task<(string Name, byte[] Contents)?> PickAsync(string extension)
    {
        using var file = await Pick(extension);
        if (file?.GetPropertyAsString("name") is not { } name) return null;
        return (name, file.GetPropertyAsByteArray("contents") ?? []);
    }

    /// <summary>Starts the app afresh (a new language): everything written is kept first.</summary>
    public static void Restart()
    {
        Sync();
        Reload();
    }

    [JSImport("reload", Module)] private static partial void Reload();
    [JSImport("keys", Module)] private static partial string[] Keys();
    [JSImport("read", Module)] private static partial string Read(string name);
    [JSImport("write", Module)] private static partial bool Write(string name, string base64);
    [JSImport("remove", Module)] private static partial void Remove(string name);
    [JSImport("pick", Module)] private static partial Task<JSObject?> Pick(string extension);
    [JSImport("download", Module)] private static partial void Download(string name, [JSMarshalAs<JSType.MemoryView>] Span<byte> bytes);
}
