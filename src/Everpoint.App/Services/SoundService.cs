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
    private readonly AudioEngine.StreamChannel? _stream;
    private readonly WavPlayer _fallback = new("notes");
    private Phrase? _phrase;
    private Recording? _recording; // the playing phrase's notes: a seek reuses what is already synthesised
    private BackingPart? _backing;
    private bool? _clicks;
    private bool _loop;
    private int _change;             // the latest tempo/tone change wins when several overlap (dragging a slider)

    /// <summary>The phrase's notes and those of the parts playing along with it, ready to stream.</summary>
    private sealed record Recording(WaveRenderer Main, IReadOnlyList<(WaveRenderer Renderer, float Gain)> Backing)
    {
        public WaveStream Stream(bool loop, int startSample) => new(Main, loop, startSample, Backing);
    }

    /// <summary>What a stream is playing, handed back with its position.</summary>
    private sealed record PhraseTag(Phrase Phrase, int Length);

    public SoundService(AudioEngine? engine)
    {
        _engine = engine;
        _stream = engine?.CreateStreamChannel();
    }

    public bool IsLowLatency => _engine is not null;

    /// <summary>The guitar tone used for everything that is played.</summary>
    public Instrument Instrument
    {
        get => _instrument;
        set
        {
            _instrument = value;
            if (value is SampledInstrument sampled) // load its recordings in the background before they are needed
                _ = Task.Run(() =>
                {
                    try { sampled.Preload(); }
                    catch (Exception ex) { Logger.Error("Sampler preload failed", ex); }
                });
        }
    }
    private Instrument _instrument = new SteelAcoustic();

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
    /// Starts the phrase at a position (whole notes from the start), optionally paused there. With the audio engine
    /// it is streamed: mixed a few milliseconds ahead while it plays, so it starts at once even for a whole song.
    /// The system player needs the whole song rendered first.
    /// </summary>
    public async Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
    {
        var instrument = Instrument;
        if (_stream is null)
        {
            var samples = await Task.Run(() => Record(phrase, instrument, clicks, null).Main.ToSamples(loop));
            _phrase = phrase;
            if (!paused) _fallback.Play(Wav.Encode(samples));
            return;
        }
        Interlocked.Increment(ref _change);
        var backing = _backing;
        var recording = await Task.Run(() =>
        {
            var r = Record(phrase, instrument, clicks, backing);
            var stream = r.Stream(loop, ToSample(phrase, startWhole));
            _stream.Start(stream, new PhraseTag(phrase, stream.Length), paused);
            return r;
        });
        (_phrase, _recording, _clicks, _loop) = (phrase, recording, clicks, loop);
    }

    /// <summary>
    /// Carries on with a changed phrase (another tempo or tone) from the same place in the music, about 0.07 s
    /// after the call, crossfading into it; paused stays paused.
    /// </summary>
    public async Task ChangePhraseAsync(Phrase phrase, bool loop, bool paused, bool? clicks)
    {
        if (_stream is null || !(_stream.IsPlaying || _stream.IsPaused))
        {
            await PlayPhraseAsync(phrase, loop, (PhrasePositionWhole ?? 0) % Math.Max(phrase.Length, 1e-6), paused, clicks);
            return;
        }
        var change = Interlocked.Increment(ref _change);
        var instrument = Instrument;
        var backing = _backing;
        var recording = await Task.Run(() =>
        {
            var r = Record(phrase, instrument, clicks, backing); // just the notes' timing: quick, nothing synthesised yet
            var replaced = _stream.Replace((old, tag) =>
            {
                if (change != Volatile.Read(ref _change) || tag is not PhraseTag was) return null; // a newer change is coming
                var whole = was.Phrase.WholeAt(Wrap(old.Position, was.Length, old.Loop) / (double)WaveRenderer.SampleRate);
                if (whole >= was.Phrase.Length && !loop) return null; // only the last notes ringing out
                var stream = r.Stream(loop, ToSample(phrase, whole % Math.Max(phrase.Length, 1e-6)));
                return (stream, new PhraseTag(phrase, stream.Length));
            });
            return replaced ? r : null;
        });
        if (recording is not null) (_phrase, _recording, _clicks, _loop) = (phrase, recording, clicks, loop);
    }

    private static Recording Record(Phrase phrase, Instrument instrument, bool? clicks, BackingPart? backing)
    {
        var renderer = new WaveRenderer(Environment.TickCount, instrument);
        if (backing is { MainMuted: true }) renderer.ExtendTo(phrase.SecondsAt(phrase.Length)); // silent, same length
        else phrase.Play(renderer);
        if (clicks is { } accents) ClickTrackRenderer.AddPhraseClicks(renderer, phrase, accents);
        var parts = backing is null
            ? []
            : backing.Tracks.Select((t, i) => (t.Record(phrase, backing.FromWhole, instrument, Environment.TickCount + i), Everpoint.Core.Import.BandBalance.Gain(t, backing.Main ?? phrase, instrument) * backing.Volume)).ToList();
        return new Recording(renderer, parts);
    }

    public Task<byte[]> RenderWavAsync(MusicElement element, BackingPart? backing = null)
    {
        var instrument = Instrument;
        return Task.Run(() =>
        {
            if (element is not Phrase phrase)
            {
                var renderer = new WaveRenderer(Environment.TickCount, instrument);
                element.Play(renderer);
                return renderer.ToWav();
            }
            // mixed exactly like playback, just as fast as it can go, until the last note has died away
            var stream = Record(phrase, instrument, null, backing).Stream(loop: false, 0);
            var samples = new List<short>(stream.Length + WaveRenderer.SampleRate);
            var piece = new float[8192];
            int read;
            while ((read = stream.Read(piece)) > 0)
                for (var i = 0; i < read; i++) samples.Add((short)Math.Clamp(piece[i] * short.MaxValue, short.MinValue, short.MaxValue));
            return Wav.Encode([.. samples]);
        });
    }

    /// <summary>The other tracks of the song to play along with the next phrase started (null = none).</summary>
    public void SetBacking(BackingPart? backing) => _backing = backing;

    /// <summary>Jumps to a position (whole notes): right away, playing or paused.</summary>
    public void SeekPhrase(double whole)
    {
        if (_stream is null || _phrase is null || _recording is null || !(_stream.IsPlaying || _stream.IsPaused)) return;
        Interlocked.Increment(ref _change);
        var stream = _recording.Stream(_loop, ToSample(_phrase, whole));
        _stream.Start(stream, new PhraseTag(_phrase, stream.Length), _stream.IsPaused);
    }

    private static int ToSample(Phrase phrase, double whole) =>
        (int)(phrase.SecondsAt(whole) * WaveRenderer.SampleRate); // follows tempo changes

    /// <summary>A timeline position within one time round: looping wraps, otherwise it stays at the end.</summary>
    private static long Wrap(long sample, int length, bool loop) =>
        length <= 0 || sample < length ? sample : loop ? sample % length : length;

    public void PausePhrase()
    {
        if (_stream is not null) _stream.Pause();
        else _fallback.Stop(); // the system player can't pause
    }

    public void ResumePhrase() => _stream?.Resume();

    public void StopPhrase()
    {
        Interlocked.Increment(ref _change);
        _stream?.Stop();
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

    public void SetPhraseLooping(bool loop)
    {
        _loop = loop;
        _stream?.SetLooping(loop);
    }

    public bool IsPhrasePlaying => _stream?.IsPlaying ?? false;
    public bool IsPhrasePaused => _stream?.IsPaused ?? false;

    /// <summary>Where the phrase is now, in whole notes from its start (wraps when looping).</summary>
    public double? PhrasePositionWhole
    {
        get
        {
            if (_stream is null) return null;
            var (tag, sample) = _stream.Position;
            if (tag is not PhraseTag t) return null;
            return t.Phrase.WholeAt(Wrap(sample, t.Length, _loop) / (double)WaveRenderer.SampleRate);
        }
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _fallback.Dispose();
    }
}
