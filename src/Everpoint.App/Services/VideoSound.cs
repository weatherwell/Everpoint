using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;

namespace Everpoint.App.Services;

/// <summary>The recording a song is heard from instead of the synthesised sound.</summary>
/// <param name="Song">The whole song at the tempo of the recording: it says which note belongs to which second.</param>
/// <param name="FromWhole">Where in the song the played part starts (a loop).</param>
/// <param name="Shift">The second of the video at which the song's first bar begins.</param>
public sealed record VideoPart(Phrase Song, double FromWhole, double Shift);

/// <summary>
/// Sound with a video in place of the strings. The video is the only clock there is: where the song stands is always
/// worked out from the second the player is at. So nothing has to be started at the right moment: while the video
/// loads, stops for data or shows something else first, the song waits, and it goes on when the video does.
/// </summary>
public sealed class VideoSound(ISoundService inner, IVideoPlayer video, IMetronome? metronome = null) : ISoundService
{
    /// <summary>Clicks are set this far ahead (seconds of the video): enough for a page busy for a moment.</summary>
    private const double ClickAhead = 0.3;

    private bool? _clicks;                                   // the metronome over the recording: null = none
    private IReadOnlyList<(double Second, bool Accent)> _beats = []; // the beats of the played part, in seconds of the video
    private double _clickedTo = double.NegativeInfinity;     // clicks are set up to this second of the video
    private double _rate = 1;
    /// <summary>A picture shows up on the screen about this much after it was worked out, in seconds.</summary>
    private const double PictureDelay = 0.065;

    private VideoPart? _next;     // what the next start plays from; null = the synthesised sound
    private VideoPart? _part;     // what is being played from
    private Phrase? _phrase;
    private bool _loop, _paused, _over;

    /// <summary>The recording for what is started from now on, or null. While the video plays only its place in the song changes.</summary>
    public void SetVideo(VideoPart? part)
    {
        _next = part;
        if (part is not null && _part is not null) _part = part;
    }

    public Instrument Instrument { get => inner.Instrument; set => inner.Instrument = value; }
    public bool IsLowLatency => inner.IsLowLatency;
    public void Play(IPlayable element) => inner.Play(element);
    public void SetBacking(BackingPart? backing) => inner.SetBacking(backing);
    public Task<byte[]> RenderWavAsync(MusicElement element, BackingPart? backing = null) => inner.RenderWavAsync(element, backing);

    public Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
    {
        if (_next is null)
        {
            Leave();
            return inner.PlayPhraseAsync(phrase, loop, startWhole, paused, clicks);
        }
        inner.StopPhrase();
        Follow(phrase, loop, paused, clicks);
        video.Seek(SecondsAt(startWhole));
        if (!paused) video.Play();
        return Task.CompletedTask;
    }

    public Task ChangePhraseAsync(Phrase phrase, bool loop, bool paused, bool? clicks)
    {
        if (_next is null && _part is null) return inner.ChangePhraseAsync(phrase, loop, paused, clicks);
        if (_next is not null && _part is not null)
        {
            Follow(phrase, loop, paused, clicks); // another speed or track: the video just runs on
            return Task.CompletedTask;
        }
        // from the strings to the recording or back, at the same place in the song
        return PlayPhraseAsync(phrase, loop, (PhrasePositionWhole ?? 0) % Math.Max(phrase.Length, 1e-6), paused, clicks);
    }

    /// <summary>The user pressed play on the video itself: the song goes along from wherever the video is.</summary>
    public void Join(Phrase phrase, bool loop, bool? clicks = null)
    {
        if (_next is null) return;
        inner.StopPhrase();
        Follow(phrase, loop, paused: false, clicks);
    }

    private void Follow(Phrase phrase, bool loop, bool paused, bool? clicks)
    {
        (_part, _phrase, _loop, _paused, _over) = (_next, phrase, loop, paused, false);
        _rate = Math.Clamp(phrase.Tempo / (double)_part!.Song.Tempo, 0.25, 2); // what YouTube offers
        video.SetRate(_rate);
        _clicks = clicks;
        var (from, to, song, shift) = (_part.FromWhole, _part.FromWhole + phrase.Length, _part.Song, _part.Shift);
        _beats = clicks is null ? [] : [.. song.Beats().Where(b => b.At >= from - 1e-9 && b.At < to - 1e-9)
            .Select(b => (song.SecondsAt(b.At) + shift, clicks == true && b.First))];
        ResetClicks();
    }

    private void Leave()
    {
        ResetClicks();
        if (_part is null) return;
        _part = null;
        video.Pause();
    }

    /// <summary>Drops the clicks set ahead: the video paused, jumped or stopped; they are set again from where it is.</summary>
    private void ResetClicks()
    {
        if (_clickedTo > double.NegativeInfinity) metronome?.CancelClicks();
        _clickedTo = double.NegativeInfinity;
    }

    /// <summary>Sets the clicks of the next moment on the audio clock, from the second the video is at.</summary>
    private void SetClicks()
    {
        if (metronome is null || _beats.Count == 0 || _paused || _over || !video.IsRunning) { ResetClicks(); return; }
        var now = video.Time;
        if (now < _clickedTo - ClickAhead * 2) ResetClicks(); // back to the loop's start, or a jump
        var from = Math.Max(_clickedTo, now);
        var to = now + ClickAhead * _rate;
        foreach (var (second, accent) in _beats)
            if (second > from && second <= to) metronome.ClickIn((second - now) / _rate, accent);
        _clickedTo = to;
    }

    private double SecondsAt(double whole) => Math.Max(0, _part!.Song.SecondsAt(_part.FromWhole + whole) + _part.Shift);

    public void SetVolume(double volume) => inner.SetVolume(volume);

    public void PausePhrase()
    {
        if (_part is null) { inner.PausePhrase(); return; }
        _paused = true;
        ResetClicks();
        video.Pause();
    }

    public void ResumePhrase()
    {
        if (_part is null) { inner.ResumePhrase(); return; }
        _paused = false;
        video.Play();
    }

    /// <summary>The video was paused or started by its own button.</summary>
    public void VideoPaused(bool paused) => _paused = paused;

    public void StopPhrase()
    {
        Leave();
        inner.StopPhrase();
    }

    public void SeekPhrase(double whole)
    {
        if (_part is null) inner.SeekPhrase(whole);
        else { ResetClicks(); video.Seek(SecondsAt(whole)); }
    }

    public Task PlayCountInAsync(double bpm, int beats) => inner.PlayCountInAsync(bpm, beats);

    public bool IsPhrasePlaying => _part is null ? inner.IsPhrasePlaying : !_paused && !_over;
    public bool IsPhrasePaused => _part is null ? inner.IsPhrasePaused : _paused;

    public double? PhrasePositionWhole => _part is null ? inner.PhrasePositionWhole : Math.Clamp(WholeNow(0), 0, _phrase!.Length);

    /// <summary>Asked for many times a second while the song plays: also the moment to see that a loop or the song is over.</summary>
    public double? PictureWhole
    {
        get
        {
            if (_part is null) return inner.PictureWhole;
            SetClicks();
            if (WholeNow(0) >= _phrase!.Length - 1e-6 && !_paused)
            {
                if (_loop)
                {
                    ResetClicks();
                    video.Seek(SecondsAt(0));
                    return 0;
                }
                _over = true;
            }
            return Math.Clamp(WholeNow(video.IsRunning ? PictureDelay : 0), 0, _phrase.Length);
        }
    }

    private double WholeNow(double ahead)
    {
        var seconds = video.Time + ahead - _part!.Shift;
        return seconds <= 0 ? -_part.FromWhole : _part.Song.WholeAt(seconds) - _part.FromWhole;
    }
}
