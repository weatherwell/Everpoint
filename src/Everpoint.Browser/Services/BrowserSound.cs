using Everpoint.App.Services;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Browser.Services;

/// <summary>
/// Sound in the browser: the same synthesis as the desktop (Everpoint.Core), a whole phrase rendered at once and
/// played by Web Audio, which also keeps its position for the cursor.
/// </summary>
public sealed class BrowserSound : ISoundService
{
    private const string PhraseChannel = "phrase", OnceChannel = "once";
    private Phrase? _phrase;
    private BackingPart? _backing;
    private bool _loop;

    public Instrument Instrument { get; set; } = new SteelAcoustic();

    public bool IsLowLatency => true;

    public void Play(IPlayable element)
    {
        var renderer = new WaveRenderer(Environment.TickCount, Instrument);
        element.Play(renderer);
        WebAudio.Play(OnceChannel, renderer.ToSamples());
    }

    public Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
    {
        var samples = Render(phrase, clicks, loop);
        _phrase = phrase;
        _loop = loop;
        WebAudio.Play(PhraseChannel, samples, loop, phrase.SecondsAt(startWhole), paused);
        return Task.CompletedTask;
    }

    public void SetBacking(BackingPart? backing) => _backing = backing;

    public Task<byte[]> RenderWavAsync(MusicElement element, BackingPart? backing = null)
    {
        if (element is not Phrase phrase)
        {
            var renderer = new WaveRenderer(Environment.TickCount, Instrument);
            element.Play(renderer);
            return Task.FromResult(renderer.ToWav());
        }
        var saved = _backing;
        _backing = backing;
        try { return Task.FromResult(Wav.Encode(Render(phrase, null, loop: false))); }
        finally { _backing = saved; }
    }

    /// <summary>The phrase with the band (if any) and the clicks, mixed as on the desktop.</summary>
    private short[] Render(Phrase phrase, bool? clicks, bool loop)
    {
        var renderer = new WaveRenderer(Environment.TickCount, Instrument);
        if (_backing is { MainMuted: true }) renderer.ExtendTo(phrase.SecondsAt(phrase.Length));
        else phrase.Play(renderer);
        if (clicks is { } accents) ClickTrackRenderer.AddPhraseClicks(renderer, phrase, accents);
        var parts = _backing is not { } backing
            ? []
            : backing.Tracks.Select((t, i) => (t.Record(phrase, backing.FromWhole, Instrument, Environment.TickCount + i),
                Everpoint.Core.Import.BandBalance.Gain(t, backing.Main ?? phrase, Instrument) * backing.Volume)).ToList();
        var stream = new WaveStream(renderer, loop, 0, parts);
        // a loop is one round exactly; otherwise until the last note has died away
        var total = loop ? stream.Length : stream.Length + WaveRenderer.SampleRate * 3;
        var mix = new float[total];
        var done = 0;
        while (done < total)
        {
            var read = stream.Read(mix.AsSpan(done));
            if (read <= 0) break;
            done += read;
        }
        var samples = new short[done];
        for (var i = 0; i < done; i++) samples[i] = (short)Math.Clamp(mix[i] * short.MaxValue, short.MinValue, short.MaxValue);
        return samples;
    }

    public void PausePhrase() => WebAudio.Pause(PhraseChannel);
    public void ResumePhrase() => WebAudio.Resume(PhraseChannel);

    public void StopPhrase()
    {
        WebAudio.Stop(PhraseChannel);
        WebAudio.Stop(OnceChannel); // a count-in that is still clicking
    }

    public void SeekPhrase(double whole)
    {
        if (_phrase is not null) WebAudio.Seek(PhraseChannel, _phrase.SecondsAt(whole));
    }

    public async Task PlayCountInAsync(double bpm, int beats)
    {
        var seconds = WebAudio.Play(OnceChannel, ClickTrackRenderer.RenderCountIn(bpm, beats));
        await Task.Delay(TimeSpan.FromSeconds(seconds));
    }

    public void SetPhraseLooping(bool loop)
    {
        _loop = loop;
        WebAudio.SetLoop(PhraseChannel, loop);
    }

    public bool IsPhrasePlaying => WebAudio.IsPlaying(PhraseChannel);
    public bool IsPhrasePaused => WebAudio.IsPaused(PhraseChannel);

    public double? PhrasePositionWhole
    {
        get
        {
            if (_phrase is null) return null;
            var seconds = WebAudio.Position(PhraseChannel);
            return seconds < 0 ? null : _phrase.WholeAt(seconds);
        }
    }
}

/// <summary>The metronome on its own: one bar of clicks looped by Web Audio.</summary>
public sealed class BrowserMetronome : IMetronome
{
    public bool IsRunning { get; private set; }

    public void Start(int bpm, int beatsPerBar = 4)
    {
        IsRunning = true;
        WebAudio.Play("metronome", ClickTrackRenderer.RenderLoop(bpm, beatsPerBar), loop: true);
    }

    public void Stop()
    {
        IsRunning = false;
        WebAudio.Stop("metronome");
    }
}
