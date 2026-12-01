using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.App.Services;

/// <summary>
/// Plays notes, chords, scales and phrases. Uses the in-app <see cref="AudioEngine"/> (a few ms of delay);
/// if no audio device can be opened it falls back to the system player.
/// </summary>
public sealed class SoundService : IDisposable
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

    public void PlayPhrase(Phrase phrase, bool loop, double startWhole = 0)
    {
        _phrase = phrase;
        var renderer = new WaveRenderer(Environment.TickCount, Instrument);
        phrase.Play(renderer);
        var samples = renderer.ToSamples(loop);
        if (_phraseChannel is null)
        {
            _fallback.Play(Wav.Encode(samples));
            return;
        }
        var start = (int)(startWhole * 4 * 60.0 / phrase.Tempo * WaveRenderer.SampleRate);
        _phraseChannel.Play(samples, loop, start);
    }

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
            return seconds * _phrase.Tempo / 60.0 / 4;
        }
    }

    public void Dispose()
    {
        _phraseChannel?.Dispose();
        _fallback.Dispose();
    }
}
