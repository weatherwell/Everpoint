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
            if (!SetField(ref _isBandOn, value) || !HasSong) return;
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
            if (!SetField(ref _isBackingTrack, value) || !HasSong) return;
            if (PhraseState != PlayState.Stopped) _ = RestartPhraseAsync(_playingPhrase);
        }
    }

    /// <summary>The song's other tracks, read once per song and track.</summary>
    private IReadOnlyList<BackingTrack> BandParts()
    {
        if (_song is null || SelectedTrack?.Value is not int track) return [];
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
        var parts = IsBandOn || IsBackingTrack ? BandParts() : [];
        var starts = _phrase.StepStarts();
        var from = _playOffset > 0 && _playOffset < starts.Count ? starts[_playOffset] : 0;
        _sound.SetBacking(parts.Count > 0
            ? new BackingPart(parts, from, IsBackingTrack ? BackingTrackVolume : 1, MainMuted: IsBackingTrack, Main: _phrase)
            : null);
    }

    /// <summary>The band on its own is no longer "under" a guitar: about as loud as the guitar part would be.</summary>
    private const float BackingTrackVolume = 2.2f;
}
