using System.Globalization;
using System.Windows.Input;
using Everpoint.App.Localization;
using Everpoint.App.Services;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Services;

namespace Everpoint.App.ViewModels;

/// <summary>
/// The song's own recording instead of the synthesised sound: a YouTube video the user adds to a song they opened.
/// The link stays in their library, on their device.
/// </summary>
public partial class MainViewModel
{
    private const double MaxVideoShift = 600;

    private readonly IVideoPlayer? _video;
    private readonly VideoSound? _videoSound;
    private string? _videoId;
    private double _videoShift;
    private bool _isVideoOn;
    private int _videoStore;
    private ICommand? _shiftVideoCommand, _changeVideoCommand, _removeVideoCommand;

    /// <summary>The page's player, for the view to place.</summary>
    public IVideoPlayer? Video => _video;

    /// <summary>The player is there (in a browser) and the song is one from a file: only that has the recording's timing.</summary>
    public bool CanUseVideo => _video is not null && HasSong;

    /// <summary>The song is heard from its video. Without one yet, switching it on asks for a link.</summary>
    public bool IsVideoOn
    {
        get => _isVideoOn && _videoId is not null;
        set
        {
            if (value == IsVideoOn) return;
            if (value && _videoId is null)
            {
                OnPropertyChanged(); // the switch goes back until there is a video
                _ = AskVideoAsync();
                return;
            }
            SwitchVideo(value);
        }
    }

    /// <summary>The panel beside the tabs. The video is heard only while it is seen there.</summary>
    public bool ShowsVideo => IsVideoOn && CanUseVideo && ShowsPhraseRows;

    /// <summary>The song's other tracks can play along.</summary>
    public bool ShowsBand => HasBand && IsSynthesised;

    /// <summary>The band and the count-in belong to the synthesised sound.</summary>
    public bool IsSynthesised => !(IsVideoOn && CanUseVideo);

    public string VideoShiftText => _videoShift.ToString("+0.00;−0.00;0.00", CultureInfo.InvariantCulture);

    public ICommand ShiftVideoCommand => _shiftVideoCommand ??= new RelayCommand(p =>
    {
        if (_videoId is null || !double.TryParse(p as string, NumberStyles.Float, CultureInfo.InvariantCulture, out var by)) return;
        ShiftVideoTo(_videoShift + by);
    });

    /// <summary>
    /// The shift typed in, in seconds (a comma or a long minus will do): any value, as long as it stays within the
    /// video. Something that isn't a number gives way to the shift as it is.
    /// </summary>
    public string VideoShiftField
    {
        get => VideoShiftText;
        set
        {
            var text = (value ?? "").Trim().Replace('−', '-').Replace(',', '.').Replace("s", "").Replace("с", "");
            if (_videoId is not null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var shift) && double.IsFinite(shift))
                ShiftVideoTo(shift);
            else OnPropertyChanged(nameof(VideoShiftField));
        }
    }

    /// <summary>How far the shift may go: the video's own length once the player knows it.</summary>
    private double VideoShiftLimit => _video?.Duration is > 0 and var length ? length : MaxVideoShift;

    private void ShiftVideoTo(double shift)
    {
        _videoShift = Math.Clamp(Math.Round(shift, 2), -VideoShiftLimit, VideoShiftLimit);
        OnPropertyChanged(nameof(VideoShiftText));
        OnPropertyChanged(nameof(VideoShiftField));
        SyncVideo(); // heard at once: the video runs on, the tabs move against it
        _ = StoreVideoSoonAsync();
    }

    public ICommand ChangeVideoCommand => _changeVideoCommand ??= new RelayCommand(() => _ = AskVideoAsync());

    public ICommand RemoveVideoCommand => _removeVideoCommand ??= new RelayCommand(() =>
    {
        SwitchVideo(false);
        SetVideo(null, 0);
        StoreVideo();
    });

    private async Task AskVideoAsync()
    {
        if (_dialogs is null || !CanUseVideo) return;
        if (PhraseState == PlayState.Playing) TogglePhrasePlayback(_phrase); // quiet while the link is looked for
        var song = _song;
        if (await _dialogs.AskVideoAsync(SongTitle) is not { } id || !ReferenceEquals(song, _song)) return;
        StopPhrase();
        SetVideo(id, 0);
        StoreVideo();
        SwitchVideo(true);
    }

    private void SwitchVideo(bool on)
    {
        _isVideoOn = on;
        OnVideoChanged();
        if (PhraseState == PlayState.Stopped) { SyncVideo(); return; }
        _cursorTimer?.Stop(); // until the other sound has started, or the silence between them looks like the end
        _ = RestartPhraseAsync(_playingPhrase); // it takes over at the same place
    }

    /// <summary>The opened song's video (null = it has none).</summary>
    private void SetVideo(string? id, double shift)
    {
        if (_video is null) return;
        if (id != _videoId)
        {
            if (PhraseState != PlayState.Stopped && IsVideoOn) StopPhrase();
            if (id is null) _video.Remove();
            else _video.Load(id);
        }
        (_videoId, _videoShift, _isVideoOn) = (id, shift, id is not null);
        OnVideoChanged();
        SyncVideo();
    }

    private void OnSongChanged()
    {
        OnPropertyChanged(nameof(HasSong));
        OnVideoChanged();
        RefreshMix();
    }

    private void OnVideoChanged()
    {
        OnPropertyChanged(nameof(ShowsBand));
        OnPropertyChanged(nameof(ShowsMixTracks));
        OnPropertyChanged(nameof(ShowsBandChips));
        OnPropertyChanged(nameof(CanUseVideo));
        OnPropertyChanged(nameof(IsVideoOn));
        OnPropertyChanged(nameof(ShowsVideo));
        OnPropertyChanged(nameof(IsSynthesised));
        OnPropertyChanged(nameof(VideoShiftText)); OnPropertyChanged(nameof(VideoShiftField));
    }

    /// <summary>Tells the sound which recording the next start is heard from and how it lies over the song.</summary>
    private void SyncVideo()
    {
        if (_videoSound is null) return;
        var starts = _phrase.StepStarts();
        var from = _playOffset > 0 && _playOffset < starts.Count ? starts[_playOffset] : 0;
        _videoSound.SetVideo(IsVideoOn && CanUseVideo && _song is { } song ? new VideoPart(_phrase.WithTempo(song.PhraseTempo), from, _videoShift) : null);
    }

    /// <summary>The player's own buttons work too: the song follows them.</summary>
    private void OnVideoEvent(VideoEvent happened)
    {
        if (_videoSound is null || !IsVideoOn) return;
        switch (happened)
        {
            case VideoEvent.Playing when ShowsVideo:
                Status = Strings.Status_Ready; // it was blocked, or still loading
                if (PhraseState == PlayState.Paused && _playingPhrase is not null)
                {
                    _videoSound.VideoPaused(false);
                    _cursorTimer?.Start();
                    PhraseState = PlayState.Playing;
                }
                else if (PhraseState == PlayState.Stopped && !_phrase.IsEmpty)
                {
                    _playOffset = HasRange ? RangeStart : 0;
                    _playingPhrase = (HasRange ? _phrase.Range(RangeStart, RangeEnd) : _phrase).WithTempo(EffectiveTempo);
                    PhraseState = PlayState.Playing;
                    _metronome?.Stop();
                    SyncVideo();
                    _videoSound.Join(_playingPhrase, IsLooping, PhraseClicks);
                    StartPhraseCursor();
                }
                break;
            case VideoEvent.Paused when PhraseState == PlayState.Playing:
                _videoSound.VideoPaused(true);
                _cursorTimer?.Stop();
                PhraseState = PlayState.Paused;
                break;
            case VideoEvent.Ended when PhraseState != PlayState.Stopped:
                StopPhrase();
                break;
            case VideoEvent.Blocked when PhraseState == PlayState.Playing:
                Status = Strings.Status_VideoBlocked;
                break;
            case VideoEvent.Refused:
                StopPhrase();
                Status = Strings.Status_VideoRefused;
                break;
        }
    }

    // ---- Kept with the song in the library ----

    /// <summary>After the last of several quick presses.</summary>
    private async Task StoreVideoSoonAsync()
    {
        var store = ++_videoStore;
        var (song, origin) = (_song, _origin);
        await Task.Delay(800);
        if (store == _videoStore && ReferenceEquals(song, _song) && origin == _origin) StoreVideo();
    }

    private void StoreVideo()
    {
        _videoStore++;
        if (_repository is null || _origin is not { SongFile: { } file } origin) return;
        try
        {
            if (_repository.LoadAll().FirstOrDefault(i => i.SongFile == file && i.Title == origin.Title) is { } item)
                _repository.Replace(item.WithVideo(_videoId, _videoShift));
        }
        catch (EverpointException ex)
        {
            Logger.Error("Couldn't keep the video with the song", ex); // it plays anyway
        }
    }
}
