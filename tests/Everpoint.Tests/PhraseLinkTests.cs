using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Export;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

/// <summary>A phrase inside a link: it comes back as it was, stays short, and a broken link does no harm.</summary>
public class PhraseLinkTests
{
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];

    private static VoicingNote Note(int s, int fret, NoteStyle? style = null, Articulation? technique = null) => new(s, fret, DropD[s] + fret, style, technique);

    private static string Told(Phrase p) => System.Text.RegularExpressions.Regex.Replace(
        System.Text.Json.JsonSerializer.Serialize<MusicElement>(p, JsonElementRepository.Options), "\"(id|createdAt)\": \".*\"", ""); // every object has its own

    private static SharedPhrase? Back(Phrase p) => PhraseLink.Read(PhraseLink.Prefix + PhraseLink.Pack(p, DropD, "SteelAcoustic"));

    [Fact]
    public void Everything_about_a_phrase_comes_back()
    {
        var curve = new Articulation(Curve: [new(0, 0), new(0.25, 2), new(1, 0.5)]);
        PhraseStep[] steps =
        [
            new PhraseStep(NoteDuration.Quarter, []).WithNotes([Note(0, 0, new NoteStyle(PalmMute: true, Accent: 1)), Note(1, 2)]),
            new PhraseStep(NoteDuration.Eighth.Triplet(), []).WithNotes([Note(3, 7, new NoteStyle(Legato: true, SlideFrom: -2, SlideOut: -1), new Articulation(2, true, true))]),
            PhraseStep.Rest(NoteDuration.Half.Dotted()),
            new PhraseStep(NoteDuration.Quarter, []).WithNotes([Note(5, 24, new NoteStyle(HarmonicShift: 24, Harmonic: HarmonicKind.Pinch, Accent: -1), curve)]),
            new PhraseStep(NoteDuration.Sixteenth, [Note(5, 24)], Tied: true),
            new PhraseStep(NoteDuration.Sixteenth, []).WithNotes([Note(4, 3, new NoteStyle(Dead: true)), Note(5, 3, new NoteStyle(LetRing: true, Staccato: true, SlideOut: 1))]),
        ];
        var phrase = new Phrase(steps, 137, 3, [new(3, 4, "Intro"), new(3, 4), new(3, 4), new(7, 8, TempoScale: 0.9)], "Мій риф ♯1");
        var back = Back(phrase)!;
        Assert.Equal(Told(phrase), Told(back.Phrase));
        Assert.Equal(DropD, back.Tuning);
        Assert.Equal("SteelAcoustic", back.Tone);
    }

    [Fact]
    public void Our_own_pieces_fit_and_come_back()
    {
        Assert.All(FeaturedCatalogue.Pieces, p =>
        {
            var phrase = (Phrase)p.ToConstruction().Element;
            var text = PhraseLink.Write(phrase, Tuning.Standard.OpenStringsMidi, p.Tone);
            Assert.NotNull(text);
            Assert.Matches("^[A-Za-z0-9_-]+$", text); // no messenger breaks it
            Assert.Equal(Told(phrase), Told(PhraseLink.Read(PhraseLink.Prefix + text)!.Phrase));
        });
    }

    [Fact]
    public void A_long_phrase_gives_no_link()
    {
        var random = new Random(1);
        var steps = Enumerable.Range(0, 1500).Select(_ => new PhraseStep(NoteDuration.Eighth, [Note(random.Next(6), random.Next(20))])).ToList();
        Assert.Null(PhraseLink.Write(new Phrase(steps), DropD, null));
    }

    [Fact]
    public void Broken_links_are_refused_quietly()
    {
        var good = PhraseLink.Prefix + PhraseLink.Pack((Phrase)FeaturedCatalogue.Start.ToConstruction().Element, Tuning.Standard.OpenStringsMidi, null);
        Assert.Null(PhraseLink.Read(null));
        Assert.Null(PhraseLink.Read(""));
        Assert.Null(PhraseLink.Read("#p="));
        Assert.Null(PhraseLink.Read("#p=%%%"));
        Assert.Null(PhraseLink.Read(good[..(good.Length / 2)])); // cut off on the way
        // any changed character: no exception, and whatever still opens is a phrase within the limits
        var random = new Random(5);
        for (var i = 0; i < 3000; i++)
        {
            var text = good.ToCharArray();
            for (var k = random.Next(1, 4); k > 0; k--) text[random.Next(3, text.Length)] = "ABCDEFGHabcdefgh0123456789-_"[random.Next(28)];
            if (PhraseLink.Read(new string(text)) is { } odd) Assert.All(odd.Phrase.Steps.SelectMany(s => s.Notes), n => Assert.InRange(n.Fret, 0, 24));
        }
    }

    [Fact]
    public void A_tiny_link_that_unpacks_into_megabytes_is_refused()
    {
        using var packed = new MemoryStream();
        packed.WriteByte(1);
        using (var deflate = new System.IO.Compression.DeflateStream(packed, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(new byte[4_000_000]);
        Assert.Null(PhraseLink.Read(PhraseLink.Prefix + System.Buffers.Text.Base64Url.EncodeToString(packed.ToArray())));
    }

    private sealed class Dialogs : IDialogService
    {
        public string? Link, Message;
        public Task ShowShareAsync(string? link, string message) { (Link, Message) = (link, message); return Task.CompletedTask; }
        public Task<string?> AskTitleAsync(string suggested) => Task.FromResult<string?>(null);
        public Task<SavedConstruction?> ShowLibraryAsync() => Task.FromResult<SavedConstruction?>(null);
        public Task<string?> PickGuitarProFileAsync() => Task.FromResult<string?>(null);
        public Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks) => Task.FromResult<int?>(null);
        public Task ShowAboutAsync() => Task.CompletedTask;
    }

    [Fact]
    public void One_shares_and_the_other_opens()
    {
        var (from, dialogs) = (new MainViewModel(), new Dialogs());
        from.AttachDialogs(dialogs);
        from.OpenStartPiece();
        from.SetTuning(Tuning.Presets[1]);
        from.Bpm = 120;
        from.ShareCommand.Execute(null);
        Assert.NotNull(dialogs.Link);

        var to = new MainViewModel();
        var tone = to.SelectedTone;
        Assert.True(to.OpenShared(dialogs.Link));
        Assert.Equal(from.PhraseSteps.Select(s => string.Join(' ', s.Notes)), to.PhraseSteps.Select(s => string.Join(' ', s.Notes)));
        Assert.Equal(120, (int)to.Bpm);
        Assert.Equal(Tuning.Presets[1].OpenStringsMidi, to.Board.Tuning.OpenStringsMidi);
        to.ClearPhraseCommand.Execute(null); // the tone and the tuning were only lent
        Assert.Same(tone, to.SelectedTone);
        Assert.Equal(Tuning.Standard.OpenStringsMidi, to.Board.Tuning.OpenStringsMidi);
    }

    [Fact]
    public void A_chord_put_together_by_hand_is_shared_and_opens_in_theory()
    {
        var (from, dialogs) = (new MainViewModel(), new Dialogs());
        from.AttachDialogs(dialogs);
        from.ModeIndex = (int)BuildMode.Chord;
        Assert.False(from.ShowsShare); // nothing of one's own in a plain chord
        from.EditAsVoicingCommand.Execute(null);
        Assert.True(from.ShowsShare && from.CanShare);
        from.ShareCommand.Execute(null);
        Assert.StartsWith(MainViewModel.VoicingPrefix, dialogs.Link);

        var to = new MainViewModel();
        Assert.True(to.OpenShared(dialogs.Link));
        Assert.True(to.IsVoicingMode);
        Assert.Equal(string.Join(' ', ((Voicing)from.Current).Notes.Select(n => (n.StringIndex, n.Fret))),
            string.Join(' ', ((Voicing)to.Current).Notes.Select(n => (n.StringIndex, n.Fret))));
    }

    [Fact]
    public void A_damaged_link_says_so_and_the_app_opens_as_ever()
    {
        var vm = new MainViewModel();
        Assert.False(vm.OpenShared(""));
        Assert.True(vm.OpenShared("#p=AAAA"));
        Assert.NotEmpty(vm.PhraseSteps);
        Assert.Equal(App.Localization.Strings.Share_Damaged, vm.Status);
    }
}
