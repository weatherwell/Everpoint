using System.Buffers;
using System.Text;
using System.Text.Json;
using Everpoint.App.Localization;
using Everpoint.Core.Export;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;

namespace Everpoint.App.Services;

/// <summary>A piece in the Community catalogue, without its notes.</summary>
/// <param name="Composer">Who wrote the music.</param>
/// <param name="Author">Who published it, when that is somebody else.</param>
public sealed record CommunityTrack(string Id, string Title, string Composer, string? Author, int Tempo, int Bars, DateTime Created, int Likes = 0);

/// <param name="IsOpen">False: the catalogue isn't running yet.</param>
public sealed record CommunityList(bool IsOpen, IReadOnlyList<CommunityTrack> Tracks);

/// <summary>What is in the editor, ready to be published.</summary>
/// <param name="Phrase">What <see cref="PhraseLink"/> writes; null = longer than the catalogue takes.</param>
/// <param name="Tab">The notes as a text tab, for the piece's page on the site (what search engines read).</param>
public sealed record Publishable(string Title, string? Phrase, int Tempo, int Bars, string Tab = "");

/// <summary>A complaint. A copyright notice also needs the last four.</summary>
public sealed record CommunityReport(string Reason, string Email, string Details, string Name = "", string Contact = "", string Work = "", bool Statements = false);

/// <summary>Who is signed in. <paramref name="Supporter"/>: 1…100 for an early supporter.</summary>
public sealed record Account(string Token, string Email, int Days, int? Supporter);

/// <summary>The catalogue refused or can't be reached; the message is for the user.</summary>
public sealed class CommunityException(string message) : Exception(message);

/// <summary>The Community catalogue on the site's server (server/functions/api).</summary>
/// <param name="send">Method, path after /api/ and JSON body (null = none) → status (0 = no connection) and the answer's JSON.</param>
public sealed class Community(Func<string, string, string?, Task<(int Status, string Body)>> send)
{
    /// <summary>What the part of the address after # starts with for a published piece.</summary>
    public const string LinkPrefix = "#t=";

    // ---- Account ----

    /// <summary>Where the key of the account signed in is kept, next to the settings.</summary>
    public static string AccountPath { get; set; } = Path.Combine(Path.GetDirectoryName(AppSettings.DefaultPath)!, "account.json");

    /// <summary>Signed in, or null.</summary>
    public Account? Account
    {
        get => _account;
        private set
        {
            _account = value;
            try
            {
                if (value is null) File.Delete(AccountPath);
                else File.WriteAllText(AccountPath, Write(w => { w.WriteString("token", value.Token); w.WriteString("email", value.Email); }));
            }
            catch (IOException ex) { Logger.Error("The account isn't kept", ex); }
            AccountChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    private Account? _account;

    public event EventHandler? AccountChanged;

    /// <summary>The account kept from the last time, before the server is asked about it.</summary>
    public void LoadAccount()
    {
        try
        {
            if (!File.Exists(AccountPath)) return;
            using var json = JsonDocument.Parse(File.ReadAllText(AccountPath));
            _account = new Account(json.RootElement.GetProperty("token").GetString()!, json.RootElement.GetProperty("email").GetString()!, 1, null);
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException) { _account = null; }
    }

    /// <summary>Asks the server who is signed in; this counts the day. Returns the early-supporter number when it was given just now.</summary>
    public async Task<int?> RefreshAccountAsync()
    {
        if (_account is not { } kept) return null;
        try
        {
            using var json = await AskAsync("POST", "me", Write(w => w.WriteString("token", kept.Token)));
            var (account, celebrate) = ReadAccount(json.RootElement, kept.Token);
            Account = account;
            return celebrate ? account.Supporter : null;
        }
        catch (CommunityException) { return null; } // offline: stays signed in; signed out: already forgotten
    }

    /// <summary>Signs in with the code sent to the address.</summary>
    public async Task SignInAsync(string email, string code)
    {
        using var json = await AskAsync("POST", "sessions", Write(w => { w.WriteString("email", email.Trim()); w.WriteString("code", code.Trim()); }));
        Account = ReadAccount(json.RootElement, null).Account;
    }

    public async Task SignOutAsync()
    {
        if (_account is not { } kept) return;
        Account = null;
        try { using var _ = await AskAsync("POST", "me/out", Write(w => w.WriteString("token", kept.Token))); }
        catch (CommunityException) { } // forgotten here; the key expires on the server by itself
    }

    private static (Account Account, bool Celebrate) ReadAccount(JsonElement root, string? token) => Read(() => (
        new Account(token ?? root.GetProperty("token").GetString()!, root.GetProperty("email").GetString()!, root.GetProperty("days").GetInt32(),
            root.GetProperty("supporter").ValueKind == JsonValueKind.Number ? root.GetProperty("supporter").GetInt32() : null),
        root.TryGetProperty("celebrate", out var c) && c.ValueKind == JsonValueKind.True));

    public async Task<CommunityList> ListAsync(string search)
    {
        using var json = await AskAsync("GET", "tracks" + (search.Trim() is { Length: > 0 } q ? "?q=" + Uri.EscapeDataString(q) : ""), null);
        return Read(() =>
        {
            var root = json.RootElement;
            return new CommunityList(root.GetProperty("open").GetBoolean(), [.. root.GetProperty("tracks").EnumerateArray().Select(t => new CommunityTrack(
                t.GetProperty("id").GetString()!, t.GetProperty("title").GetString()!, t.GetProperty("composer").GetString()!, t.GetProperty("author").GetString(),
                t.GetProperty("tempo").GetInt32(), t.GetProperty("bars").GetInt32(),
                DateTimeOffset.FromUnixTimeMilliseconds(t.GetProperty("created").GetInt64()).LocalDateTime,
                t.TryGetProperty("likes", out var likes) && likes.ValueKind == JsonValueKind.Number ? likes.GetInt32() : 0))]);
        });
    }

    /// <summary>A piece with its notes, ready to open.</summary>
    public async Task<SavedConstruction> OpenAsync(string id)
    {
        using var json = await AskAsync("GET", "tracks/" + Uri.EscapeDataString(id), null);
        var (title, phrase) = Read(() => (json.RootElement.GetProperty("title").GetString(), json.RootElement.GetProperty("phrase").GetString()));
        // somebody else's data: read with the same care as a link
        if (string.IsNullOrWhiteSpace(title) || PhraseLink.Read(PhraseLink.Prefix + phrase) is not { Tuning.Count: 6 } shared) throw new CommunityException(Strings.Community_Damaged);
        var p = shared.Phrase;
        var named = new Phrase(p.Steps, p.Tempo, p.BeatsPerBar, p.Bars, title); // the title it was published under
        return new SavedConstruction(title, named) { Tuning = shared.Tuning, Tone = shared.Tone };
    }

    // ---- Likes ----

    /// <summary>The key a Featured piece is liked under.</summary>
    public static string FeaturedLikeKey(string key) => "f:" + key;

    /// <summary>How many likes each Featured piece has, and what the account signed in likes.</summary>
    public async Task<(IReadOnlyDictionary<string, int> Counts, IReadOnlySet<string> Mine)> LikesAsync()
    {
        using var json = await AskAsync("POST", "likes", Write(w => { if (Account is { } a) w.WriteString("token", a.Token); }));
        return Read(() => (
            (IReadOnlyDictionary<string, int>)json.RootElement.GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32()),
            (IReadOnlySet<string>)json.RootElement.GetProperty("mine").EnumerateArray().Select(e => e.GetString()!).ToHashSet()));
    }

    /// <summary>Likes or unlikes, signed in; returns how many likes the piece has now.</summary>
    public async Task<int> LikeAsync(string item, bool like)
    {
        using var json = await AskAsync("POST", "likes/" + Uri.EscapeDataString(item), Write(w =>
        {
            w.WriteString("token", Account?.Token ?? "");
            w.WriteBoolean("like", like);
        }));
        return Read(() => json.RootElement.GetProperty("count").GetInt32());
    }

    /// <summary>Has a code sent to the address; signing in needs it.</summary>
    public async Task SendCodeAsync(string email)
    {
        using var _ = await AskAsync("POST", "codes", Write(w => w.WriteString("email", email.Trim())));
    }

    /// <summary>Publishes; returns the piece's id.</summary>
    /// <param name="author">Who publishes; empty = whoever wrote the music.</param>
    public async Task<string> PublishAsync(Publishable piece, string title, string composer, string author, bool hasRights)
    {
        using var json = await AskAsync("POST", "tracks", Write(w =>
        {
            w.WriteString("title", title.Trim());
            w.WriteString("composer", composer.Trim());
            w.WriteString("author", author.Trim());
            w.WriteString("token", Account?.Token ?? "");
            w.WriteBoolean("rights", hasRights);
            w.WriteString("phrase", piece.Phrase);
            w.WriteNumber("tempo", piece.Tempo);
            w.WriteNumber("bars", piece.Bars);
            if (piece.Tab.Length > 0) w.WriteString("tab", piece.Tab);
        }));
        return Read(() => json.RootElement.GetProperty("id").GetString()!);
    }

    /// <summary>Complains about a piece. True: it is out of the catalogue already.</summary>
    public async Task<bool> ReportAsync(string id, CommunityReport report)
    {
        using var json = await AskAsync("POST", $"tracks/{Uri.EscapeDataString(id)}/report", Write(w =>
        {
            w.WriteString("reason", report.Reason);
            w.WriteString("email", report.Email.Trim());
            w.WriteString("details", report.Details.Trim());
            w.WriteString("name", report.Name.Trim());
            w.WriteString("contact", report.Contact.Trim());
            w.WriteString("work", report.Work.Trim());
            w.WriteBoolean("statements", report.Statements);
        }));
        return Read(() => json.RootElement.GetProperty("held").GetBoolean());
    }

    private static string Write(Action<Utf8JsonWriter> fields)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            fields(w);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>The key is no longer known to the server: forgotten here too.</summary>
    private string SignedOut()
    {
        if (_account is not null) Account = null;
        return Strings.Community_SignedOut;
    }

    private static T Read<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            Logger.Error("The catalogue's answer is odd", ex);
            throw new CommunityException(Strings.Community_Failed);
        }
    }

    private async Task<JsonDocument> AskAsync(string method, string path, string? body)
    {
        var (status, text) = await send(method, path, body);
        if (status == 0) throw new CommunityException(Strings.Community_Offline);
        JsonDocument json;
        try { json = JsonDocument.Parse(text); }
        catch (JsonException) { throw new CommunityException(Strings.Community_Failed); } // a page instead of an answer: no server behind it
        if (status is >= 200 and < 300) return json;
        using (json)
            throw new CommunityException((json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("error", out var e) ? e.ToString() : "") switch
            {
                "closed" => Strings.Community_Closed,
                "banned" => Strings.Community_Banned,
                "code" => Strings.Community_WrongCode,
                "signedout" => SignedOut(),
                "wait" => Strings.Community_Wait,
                "limit" => Strings.Community_Limit,
                "removed" => Strings.Community_WasRemoved,
                "gone" => Strings.Community_Gone,
                "invalid" => Strings.Community_Invalid,
                _ => Strings.Community_Failed,
            });
    }
}
