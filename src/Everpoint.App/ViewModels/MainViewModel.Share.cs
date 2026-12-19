using System.Windows.Input;
using Everpoint.App.Localization;
using Everpoint.App.Services;
using Everpoint.Core.Export;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;
using Everpoint.Core.Storage;

namespace Everpoint.App.ViewModels;

/// <summary>Share: the phrase as a link that has all of it inside, and opening such a link. Nothing is stored anywhere.</summary>
public sealed partial class MainViewModel
{
    private ICommand? _shareCommand;
    public ICommand ShareCommand => _shareCommand ??= new RelayCommand(async () => await ShareAsync());

    /// <summary>"#v=": a chord put together by hand in Theory, packed as a phrase of one step; it opens in Theory again.</summary>
    public const string VoicingPrefix = "#v=";

    /// <summary>Share is offered where there is something of one's own to send: the editor, and a chord put together by hand.</summary>
    public bool ShowsShare => IsPhraseMode || IsVoicingMode;
    public bool CanShare => IsPhraseMode || (IsVoicingMode && !_voicing.IsEmpty);

    private async Task ShareAsync()
    {
        if (_dialogs is null) return;
        if (IsVoicingMode && !_voicing.IsEmpty)
        {
            var chord = new Phrase([new PhraseStep(new NoteDuration(1, 1), _voicing.Notes)], (int)Bpm);
            var packed = PhraseLink.Write(chord, Board.Tuning.OpenStringsMidi, ((Instrument)SelectedTone.Value).Id);
            await _dialogs.ShowShareAsync(packed is null ? null : VoicingPrefix + packed, Strings.Share_VoicingHint);
            return;
        }
        if (!IsPhraseMode) return;
        if (_phrase.IsEmpty)
        {
            Status = Strings.Share_Empty;
            return;
        }
        // as with ▶: a selected part is meant when there is one
        var part = HasRange ? _phrase.Range(RangeStart, RangeEnd) : _phrase;
        var shared = new Phrase(part.Steps, (int)Bpm, part.BeatsPerBar, part.Bars, SharedTitle);
        var link = PhraseLink.Write(shared, Board.Tuning.OpenStringsMidi, ((Instrument)SelectedTone.Value).Id);
        await _dialogs.ShowShareAsync(link is null ? null : PhraseLink.Prefix + link,
            link is null ? HasRange ? Strings.Share_PartTooLong : Strings.Share_TooLong
            : HasRange ? Strings.Share_PartHint : Strings.Share_Hint);
    }

    private string? SharedTitle => _origin is { Mode: BuildMode.Phrase } o ? o.Title : HasSong ? SongTitle : _phrase.Title;

    /// <summary>The whole phrase in the editor for the Community catalogue, or null when there is none.</summary>
    internal Publishable? ToPublish()
    {
        if (_phrase.IsEmpty) return null;
        var phrase = new Phrase(_phrase.Steps, (int)Bpm, _phrase.BeatsPerBar, _phrase.Bars, SharedTitle);
        var tab = TextTab.Write(phrase, OpenStringNames);
        if (tab.Length > MaxPublishedTab) tab = tab[..tab.LastIndexOf("\n\n", MaxPublishedTab, StringComparison.Ordinal)] + "\n\n…"; // whole rows
        return new Publishable(SharedTitle ?? "", PhraseLink.Write(phrase, Board.Tuning.OpenStringsMidi, ((Instrument)SelectedTone.Value).Id, PhraseLink.MaxPublished),
            (int)Bpm, _phrase.BarCount, tab);
    }

    /// <summary>How long a text tab the site's page of a piece shows at most.</summary>
    private const int MaxPublishedTab = 12000;

    /// <summary>The catalogue on the server; null on the desktop.</summary>
    public Community? Community
    {
        get => _community;
        set
        {
            if (_community is not null) _community.AccountChanged -= OnAccountChanged;
            _community = value;
            if (value is not null) value.AccountChanged += OnAccountChanged;
        }
    }
    private Community? _community;

    /// <summary>A link to a published piece: the app opens as ever and shows the piece as soon as it has come.</summary>
    internal async Task OpenPublishedAsync(string id)
    {
        Status = Strings.Community_Opening;
        var before = _phrase;
        try
        {
            var piece = await Community!.OpenAsync(id);
            if (!ReferenceEquals(before, _phrase)) return; // the user has begun something meanwhile
            OpenLent(piece);
            Status = Strings.Share_Opened;
        }
        catch (CommunityException ex) { Status = ex.Message; }
    }

    /// <summary>
    /// Opens the phrase in the address the app was started with (its part after #). False: there is none. A link that was
    /// cut off on its way says so.
    /// </summary>
    public bool OpenShared(string? fragment)
    {
        if (Community is not null && fragment is not null && fragment.StartsWith(Community.LinkPrefix, StringComparison.Ordinal))
        {
            OpenStartPiece();
            _ = OpenPublishedAsync(fragment[Community.LinkPrefix.Length..]);
            return true;
        }
        if (fragment is not null && fragment.StartsWith(VoicingPrefix, StringComparison.Ordinal))
        {
            OpenStartPiece();
            if (PhraseLink.Read(PhraseLink.Prefix + fragment[VoicingPrefix.Length..]) is { } chord && chord.Tuning.Count == Board.StringCount
                && chord.Phrase.Steps is [var step] && step.Notes.Count > 0)
            {
                SetVoicing(new Voicing(step.Notes));
                Status = Strings.Share_Opened;
            }
            else Status = Strings.Share_Damaged;
            return true;
        }
        if (fragment is null || !fragment.StartsWith(PhraseLink.Prefix, StringComparison.Ordinal)) return false;
        if (PhraseLink.Read(fragment) is not { } shared || shared.Tuning.Count != Board.StringCount)
        {
            OpenStartPiece();
            Status = Strings.Share_Damaged;
            return true;
        }
        OpenLent(new SavedConstruction(shared.Phrase.Name, shared.Phrase) { Tuning = shared.Tuning, Tone = shared.Tone });
        Status = Strings.Share_Opened;
        return true;
    }
}
