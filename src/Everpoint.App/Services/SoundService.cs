using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.App.Services;

/// <summary>
/// Plays notes, chords, scales and phrases. Uses the in-app <see cref="AudioEngine"/> (a few ms of delay);
/// if no audio device can be opened it falls back to the system player.
/// </summary>
public sealed class SoundService : ISoundService, IDisposable
{
    private readonly AudioEngine? _engine;
    private readonly AudioEngine.Channel? _phraseChannel;
    private readonly WavPlayer _fallback = new("notes");
    private Phrase? _phrase;

    public SoundService(AudioEngine? engine)
    {
        _engine = engine;
        _phraseChannel = engine?.CreateChannel();
    }

    public bool IsLowLatency => _engine is not null;

    /// <summary>The guitar tone used for everything that is played.</summary>
    public Instrument Instrument { get; set; } = new SteelAcoustic();

    /// <summary>A short sound: rings together with what is already ringing.</summary>
    public void Play(IPlayable element)
    {
        var renderer = new WaveRenderer(Environment.TickCount, Instrument);
        element.Play(renderer);
        if (_engine is not null) _engine.PlayOneShot(renderer.ToSamples());
        else _fallback.Play(renderer.ToWav());
    }

    // ---- Phrase playback: play / pause / resume / loop, position from the audio clock ----

    /// <summary>
    /// Renders the phrase in the background (a whole song takes a second or so) and starts it at a position
    /// (whole notes from the start). Optionally stays paused there.
    /// </summary>
    public async Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
    {
        var instrument = Instrument;
        var samples = await Task.Run(() =>
        {
            var renderer = new WaveRenderer(Environment.TickCount, instrument);
            phrase.Play(renderer);
            if (clicks is { } accents) ClickTrackRenderer.AddPhraseClicks(renderer, phrase, accents);
            return renderer.ToSamples(loop);
        });
        _phrase = phrase;
        if (_phraseChannel is null)
        {
            if (!paused) _fallback.Play(Wav.Encode(samples));
            return;
        }
        _phraseChannel.Play(samples, loop, ToSample(startWhole));
        if (paused) _phraseChannel.Pause();
    }

    /// <summary>Jumps to a position (whole notes) without re-rendering — works while playing or paused.</summary>
    public void SeekPhrase(double whole)
    {
        if (_phraseChannel is null || _phrase is null) return;
        _phraseChannel.Seek(ToSample(whole));
    }

    private int ToSample(double whole) =>
        _phrase is null ? 0 : (int)(_phrase.SecondsAt(whole) * WaveRenderer.SampleRate); // follows tempo changes

    public void PausePhrase()
    {
        if (_phraseChannel is not null) _phraseChannel.Pause();
        else _fallback.Stop(); // the system player can't pause
    }

    public void ResumePhrase() => _phraseChannel?.Resume();

    public void StopPhrase()
    {
        _phraseChannel?.Stop();
        _fallback.Stop();
        _engine?.StopOneShots(); // a count-in that is still clicking
    }

    public async Task PlayCountInAsync(double bpm, int beats)
    {
        if (_engine is null) return; // the system player can't keep time with the phrase: no count-in
        var clicks = ClickTrackRenderer.RenderCountIn(bpm, beats);
        var length = TimeSpan.FromSeconds(clicks.Length / (double)WaveRenderer.SampleRate);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        _engine.PlayOneShot(clicks);
        // sleep most of it, then wait the last few milliseconds precisely so the phrase starts on the beat
        var sleep = length - TimeSpan.FromMilliseconds(25);
        if (sleep > TimeSpan.Zero) await Task.Delay(sleep);
        while (clock.Elapsed < length) Thread.SpinWait(200);
    }

    public void SetPhraseLooping(bool loop) => _phraseChannel?.SetLooping(loop);

    public bool IsPhrasePlaying => _phraseChannel?.IsPlaying ?? false;
    public bool IsPhrasePaused => _phraseChannel?.IsPaused ?? false;

    /// <summary>Where the phrase is now, in whole notes from its start (wraps when looping).</summary>
    public double? PhrasePositionWhole
    {
        get
        {
            if (_phraseChannel is null || _phrase is null) return null;
            var seconds = _phraseChannel.Position / (double)WaveRenderer.SampleRate;
            return _phrase.WholeAt(seconds);
        }
    }

    public void Dispose()
    {
        _phraseChannel?.Dispose();
        _fallback.Dispose();
    }
}
