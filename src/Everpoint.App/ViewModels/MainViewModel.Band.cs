using Everpoint.App.Services;
using Everpoint.Core.Import;

namespace Everpoint.App.ViewModels;

/// <summary>Playing along with the band: the other tracks of an opened song sound together with the part on the neck.</summary>
public sealed partial class MainViewModel
{
    private bool _isBandOn = true;
    private (GuitarProFile Song, int Track, IReadOnlyList<BackingTrack> Parts)? _band;

    /// <summary>The other tracks of the song (bass, drums, other guitars, melody) play quietly along.</summary>
    public bool IsBandOn
    {
        get => _isBandOn;
        set
        {
            if (!SetField(ref _isBandOn, value)) return;
            if (value) _mutedTracks.Clear(); // the band as a whole: everyone again
            RefreshMix();
            if (!HasBand) return;
            if (PhraseState != PlayState.Stopped) _ = RestartPhraseAsync(_playingPhrase); // the band joins in or stops
        }
    }

    private bool _isBackingTrack;

    /// <summary>
    /// Backing track: everything but your part, at full level — you play the part yourself, while the neck and
    /// the tab strip still follow it.
    /// </summary>
    public bool IsBackingTrack
    {
        get => _isBackingTrack;
        set
        {
            if (!SetField(ref _isBackingTrack, value)) return;
            RefreshMix();
            if (!HasBand) return;
            if (PhraseState != PlayState.Stopped) _ = RestartPhraseAsync(_playingPhrase);
        }
    }

    /// <summary>The band written with a song in Create (drums, bass, melody); null for any other phrase.</summary>
    private IReadOnlyList<BackingTrack>? _createdBand;

    /// <summary>The track number of the guitar in a written song's mix (its band is 1, 2, 3).</summary>
    private const int CreatedGuitar = 0;

    /// <summary>A band plays along: an opened song's other tracks, or the band of a song written in Create.</summary>
    private bool HasBand => HasSong || _createdBand is { Count: > 0 } && IsPhraseMode;

    /// <summary>Lets go of a written song's band (another phrase or song is opened).</summary>
    private void DropCreatedBand() => _createdBand = null;

    /// <summary>The song's other tracks, read once per song and track.</summary>
    private IReadOnlyList<BackingTrack> BandParts()
    {
        if (_song is null) return _createdBand ?? [];
        if (SelectedTrack?.Value is not int track) return [];
        if (_band is not { } band || !ReferenceEquals(band.Song, _song) || band.Track != track)
        {
            _band = (_song, track, _song.BackingTracks(exceptTrack: track));
            Core.Services.Logger.Info($"Band: {string.Join(", ", _band.Value.Parts.Select(p => $"{p.Name} ({p.Kind})"))}");
        }
        return _band.Value.Parts;
    }

    /// <summary>Tells the sound which parts play along with what is about to start (a part chosen with A–B starts later in the song).</summary>
    private void SyncBand()
    {
        if (_sound is null) return;
        SyncVideo();
        var backing = PlaysBacking;
        var parts = IsBandOn || backing ? BandParts().Where(p => !_mutedTracks.Contains(p.Index)).ToList() : [];
        var starts = _phrase.StepStarts();
        var from = _playOffset > 0 && _playOffset < starts.Count ? starts[_playOffset] : 0;
        _sound.SetBacking(parts.Count > 0 || backing // yours silent even with every other track off
            ? new BackingPart(parts, from, backing ? BackingTrackVolume : 1, MainMuted: backing, Main: _phrase)
            : null);
    }

    /// <summary>
    /// Your part is left out only in a song that has other tracks to play: the switch is kept for the next such song, but
    /// a piece from the library (or a song with you alone) would otherwise be silent.
    /// </summary>
    private bool PlaysBacking => IsBackingTrack && HasBand && BandParts().Count > 0;

    // ---- Every track of the song, each heard or not ----

    private readonly HashSet<int> _mutedTracks = [];
    private object? _mixSong;

    /// <summary>The song's tracks in the play-along menu: yours (on the neck) first, then the others.</summary>
    public IReadOnlyList<MixTrackViewModel> MixTracks { get; private set; } = [];

    /// <summary>The menu shows the tracks one by one (a song from a file, heard from its own sound).</summary>
    public bool ShowsMixTracks => ShowsBand && MixTracks.Count > 1;

    /// <summary>A song with no other tracks listed: the band and the backing track as two switches.</summary>
    public bool ShowsBandChips => ShowsBand && !ShowsMixTracks;

    /// <summary>A new song or track: the list again (a new song starts with everyone heard).</summary>
    private void RefreshMix()
    {
        object? source = _song ?? (object?)_createdBand;
        if (!ReferenceEquals(_mixSong, source)) { _mixSong = source; _mutedTracks.Clear(); }
        var mine = _song is null ? (_createdBand is { Count: > 0 } ? CreatedGuitar : null) : SelectedTrack?.Value as int?;
        if (source is null || mine is null)
        {
            if (MixTracks.Count > 0) { MixTracks = []; OnPropertyChanged(nameof(MixTracks)); }
            OnPropertyChanged(nameof(ShowsMixTracks));
            OnPropertyChanged(nameof(ShowsBandChips));
            return;
        }
        if (MixTracks.FirstOrDefault()?.Index != mine || MixTracks.Count != BandParts().Count + 1)
        {
            MixTracks = [new(this, mine.Value, SelectedTrack?.Label ?? Everpoint.App.Localization.Strings.Create_GuitarTrack, isMine: true),
                .. BandParts().Select(p => new MixTrackViewModel(this, p.Index, p.Name, isMine: false))];
            OnPropertyChanged(nameof(MixTracks));
        }
        else foreach (var track in MixTracks) track.Refresh();
        OnPropertyChanged(nameof(ShowsMixTracks));
        OnPropertyChanged(nameof(ShowsBandChips));
    }

    internal bool IsTrackHeard(MixTrackViewModel track) =>
        track.IsMine ? !IsBackingTrack : (IsBandOn || IsBackingTrack) && !_mutedTracks.Contains(track.Index);

    internal void SetTrackHeard(MixTrackViewModel track, bool heard)
    {
        if (track.IsMine) { IsBackingTrack = !heard; return; }
        if (heard) _mutedTracks.Remove(track.Index);
        else _mutedTracks.Add(track.Index);
        var anyone = BandParts().Any(p => !_mutedTracks.Contains(p.Index));
        if (anyone && !IsBandOn) { SetField(ref _isBandOn, true, nameof(IsBandOn)); }
        else if (!anyone && IsBandOn) { SetField(ref _isBandOn, false, nameof(IsBandOn)); }
        RefreshMix();
        if (HasBand && PhraseState != PlayState.Stopped) _ = RestartPhraseAsync(_playingPhrase);
    }

    /// <summary>The band on its own is no longer "under" a guitar: about as loud as the guitar part would be.</summary>
    private const float BackingTrackVolume = 2.2f;
}
