using Everpoint.App.Localization;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

/// <summary>The Community tab against a pretended server (the real one has its own checks: server/check.mjs).</summary>
public class CommunityTests
{
    private readonly List<(string Method, string Path, string? Body)> _asked = [];
    private (int, string) _answer = (200, """{"open":true,"tracks":[{"id":"abc","created":1765990000000,"title":"Riff","composer":"J. S. Bach","author":"Ann","tempo":120,"bars":4}]}""");
    private readonly Community _community;
    private readonly JsonElementRepository _library = new(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json"));

    public CommunityTests() => _community = new Community((method, path, body) =>
    {
        _asked.Add((method, path, body));
        return Task.FromResult(_answer);
    });

    private static Publishable Piece()
    {
        var vm = new MainViewModel();
        vm.OpenStartPiece();
        return vm.ToPublish()!;
    }

    private LibraryViewModel Library()
    {
        var library = new LibraryViewModel(_library, community: _community);
        library.ShowCommunityCommand.Execute(null);
        return library;
    }

    [Fact]
    public void The_third_tab_lists_what_is_published_and_the_others_still_work()
    {
        var library = Library();
        Assert.True(library.IsCommunity);
        Assert.True(library.IsCommunityOpen);
        Assert.False(library.IsFeatured || library.IsMine);
        Assert.Equal("Riff", Assert.Single(library.Items).Title);
        Assert.StartsWith("J. S. Bach · Tab: Ann · ", library.Items[0].Kind);
        library.Selected = library.Items[0];
        Assert.False(library.CanDelete);

        library.ShowFeaturedCommand.Execute(false);
        Assert.True(library.IsMine);
        Assert.Empty(library.Items);
        library.ShowCommunityCommand.Execute(null);
        library.ShowFeaturedCommand.Execute(true);
        Assert.True(library.IsFeatured);
        Assert.Equal(FeaturedCatalogue.Pieces.Count, library.Items.Count);
        Assert.False(new LibraryViewModel(_library).HasCommunity); // the desktop
    }

    [Theory]
    [InlineData(200, """{"open":false,"tracks":[]}""", nameof(Strings.Community_Closed))]
    [InlineData(200, """{"open":true,"tracks":[]}""", nameof(Strings.Community_Empty))]
    [InlineData(0, "", nameof(Strings.Community_Offline))]
    [InlineData(404, "<html>", nameof(Strings.Community_Failed))]
    [InlineData(200, "{}", nameof(Strings.Community_Failed))]
    public void An_empty_list_says_why(int status, string body, string text)
    {
        _answer = (status, body);
        var library = Library();
        Assert.True(library.IsEmpty);
        Assert.Equal(text == nameof(Strings.Community_Empty), library.IsCommunityOpen);
        Assert.Equal(Strings.ResourceManager.GetString(text, Strings.Culture), library.EmptyText);
    }

    [Fact]
    public async Task A_piece_is_published_and_opens_the_same()
    {
        var piece = Piece();
        Community.AccountPath = Path.Combine(Path.GetTempPath(), $"everpoint-account-{Guid.NewGuid():N}.json");
        _answer = (201, """{"token":"k","email":"a@b.cc","days":1,"supporter":null,"celebrate":false}""");
        await _community.SignInAsync("a@b.cc", " 123456 ");
        Assert.Equal("123456", System.Text.Json.JsonDocument.Parse(_asked[^1].Body!).RootElement.GetProperty("code").GetString());
        Assert.Equal("a@b.cc", _community.Account?.Email);
        _answer = (201, """{"id":"xyz"}""");
        Assert.Equal("xyz", await _community.PublishAsync(piece, " My \"riff\" ", "Bach", "", hasRights: true));
        var (method, path, body) = _asked[^1];
        Assert.Equal(("POST", "tracks"), (method, path));
        using var sent = System.Text.Json.JsonDocument.Parse(body!);
        Assert.Equal("My \"riff\"", sent.RootElement.GetProperty("title").GetString());
        Assert.Equal("k", sent.RootElement.GetProperty("token").GetString());
        Assert.True(sent.RootElement.GetProperty("rights").GetBoolean());
        File.Delete(Community.AccountPath);

        _answer = (200, $$"""{"title":"My riff","phrase":"{{piece.Phrase}}"}""");
        var vm = new MainViewModel { Community = _community };
        Assert.True(vm.OpenShared("#t=xyz"));
        Assert.Equal("tracks/xyz", _asked[^1].Path);
        Assert.Equal(Strings.Share_Opened, vm.Status);
        Assert.Equal(217, vm.PhraseSteps.Count);
        Assert.Equal("My riff", vm.ToPublish()!.Title);
    }

    [Fact]
    public async Task Refusals_are_told_in_words()
    {
        _answer = (403, """{"error":"banned"}""");
        Assert.Equal(Strings.Community_Banned, (await Assert.ThrowsAsync<CommunityException>(() => _community.PublishAsync(Piece(), "t", "c", "a", true))).Message);
        _answer = (404, """{"error":"gone"}""");
        var vm = new MainViewModel { Community = _community };
        vm.OpenShared("#t=old");
        Assert.Equal(Strings.Community_Gone, vm.Status);
        Assert.NotEmpty(vm.PhraseSteps); // the start piece
        _answer = (200, """{"title":"x","phrase":"AAAA"}""");
        Assert.Equal(Strings.Community_Damaged, (await Assert.ThrowsAsync<CommunityException>(() => _community.OpenAsync("x"))).Message);
    }

    [Fact]
    public void Nothing_to_publish_from_an_empty_editor()
    {
        Assert.Null(new MainViewModel().ToPublish());
        Assert.NotNull(Piece().Phrase);
    }
}
