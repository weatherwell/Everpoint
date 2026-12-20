using System.Diagnostics;
using Avalonia.Threading;
using Everpoint.App.Services;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Browser.Services;

/// <summary>
/// Sound in the browser: the same synthesis as the desktop (Everpoint.Core), played by Web Audio. A phrase is streamed:
/// the page has one thread for everything, so a whole song is never rendered at once, but a fraction of a second at a
/// time, between two frames, a couple of seconds ahead of what is heard.
/// </summary>
public sealed class BrowserSound : ISoundService
{
    private const string OnceChannel = "once";
    private const int PieceSamples = 4096; // about 0.09 s

    public void SetVolume(double volume) => WebAudio.SetVolume(volume);

    /// <summary>Ready before it starts, so the next pieces are never late.</summary>
    private const double LeadSeconds = 0.25;
    /// <summary>Kept ready while playing: covers a busy moment on the page, or a timer slowed down in the background.</summary>
    private const double AheadSeconds = 2.5;
    /// <summary>How long one go at it may hold the page: less than a frame.</summary>
    private const double SliceMs = 8;

    private readonly DispatcherTimer _pump;
    private readonly float[] _piece = new float[PieceSamples];
    private PhraseRecording? _recording;
    private WaveStream? _stream;
    private BackingPart? _backing;
    private bool _loop;
    private int _change; // the latest start, change or stop wins when a recording takes a moment to make

    public BrowserSound() =>
        _pump = new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Normal, (_, _) => Pump()) { IsEnabled = false };

    public Instrument Instrument { get; set; } = new SteelAcoustic();

    public bool IsLowLatency => true;

    public void Play(IPlayable element)
    {
        var renderer = new WaveRenderer(Environment.TickCount, Instrument);
        element.Play(renderer);
        WebAudio.Play(OnceChannel, renderer.ToSamples());
    }

    public void SetBacking(BackingPart? backing) => _backing = backing;

    public async Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
    {
        var change = ++_change;
        if (await PhraseRecording.MakeInStepsAsync(phrase, Instrument, clicks, _backing, () => change == _change) is not { } recording) return;
        Start(recording, loop, startWhole, paused);
    }

    /// <summary>Another tempo, tone or track: what plays carries on until the new sound is ready, which takes over at the same place.</summary>
    public async Task ChangePhraseAsync(Phrase phrase, bool loop, bool paused, bool? clicks)
    {
        var change = ++_change;
        if (await PhraseRecording.MakeInStepsAsync(phrase, Instrument, clicks, _backing, () => change == _change) is not { } recording) return;
        Start(recording, loop, (PhrasePositionWhole ?? 0) % Math.Max(phrase.Length, 1e-6), !IsPhrasePlaying && (IsPhrasePaused || paused));
    }

    private void Start(PhraseRecording recording, bool loop, double startWhole, bool paused)
    {
        _recording = recording;
        _loop = loop;
        _stream = recording.Stream(loop, startWhole);
        WebAudio.StartSong(_stream.Position, paused);
        Fill(LeadSeconds, double.MaxValue);
        _pump.Start();
    }

    private void Pump()
    {
        // nearly run dry (the page was busy): sound comes before a smooth picture
        Fill(AheadSeconds, WebAudio.SongAhead() < LeadSeconds ? SliceMs * 4 : SliceMs);
    }

    /// <summary>Renders until <paramref name="seconds"/> are ready or the time is up.</summary>
    private void Fill(double seconds, double milliseconds)
    {
        if (_stream is not { } stream) { _pump.Stop(); return; }
        var started = Stopwatch.GetTimestamp();
        while (WebAudio.SongAhead() < seconds && Stopwatch.GetElapsedTime(started).TotalMilliseconds < milliseconds)
        {
            var from = stream.Position;
            var read = stream.Read(_piece);
            if (read > 0) WebAudio.PushSong(_piece.AsSpan(0, read), from);
            if (!stream.IsFinished) continue;
            WebAudio.EndSong();
            _stream = null;
            _pump.Stop();
            return;
        }
    }

    /// <summary>Like playback, as fast as it goes, with a pause for the page between two pieces.</summary>
    public async Task<byte[]> RenderWavAsync(MusicElement element, BackingPart? backing = null)
    {
        if (element is not Phrase phrase)
        {
            var renderer = new WaveRenderer(Environment.TickCount, Instrument);
            element.Play(renderer);
            return renderer.ToWav();
        }
        var recording = (await PhraseRecording.MakeInStepsAsync(phrase, Instrument, null, backing, () => true))!;
        var stream = recording.Stream(loop: false);
        var samples = new List<short>(stream.Length + WaveRenderer.SampleRate * 3);
        var piece = new float[PieceSamples];
        var started = Stopwatch.GetTimestamp();
        int read;
        while ((read = stream.Read(piece)) > 0)
        {
            for (var i = 0; i < read; i++) samples.Add((short)Math.Clamp(piece[i] * short.MaxValue, short.MinValue, short.MaxValue));
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds < 25) continue;
            await Task.Delay(1);
            started = Stopwatch.GetTimestamp();
        }
        return Wav.Encode([.. samples]);
    }

    public void PausePhrase() => WebAudio.PauseSong();
    public void ResumePhrase() => WebAudio.ResumeSong();

    public void StopPhrase()
    {
        _change++;
        _stream = null;
        _recording = null;
        _pump.Stop();
        WebAudio.StopSong();
        WebAudio.StopCountIn();
    }

    public void SeekPhrase(double whole)
    {
        if (_recording is null || !(IsPhrasePlaying || IsPhrasePaused)) return;
        Start(_recording, _loop, whole, IsPhrasePaused);
    }

    public async Task PlayCountInAsync(double bpm, int beats)
    {
        var seconds = WebAudio.CountIn(ClickTrackRenderer.RenderCountIn(bpm, beats));
        // a little early: the song resumed now is put exactly at the end of the last beat
        await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, seconds - 0.12)));
    }

    public bool IsPhrasePlaying => WebAudio.IsSongPlaying();
    public bool IsPhrasePaused => WebAudio.IsSongPaused();

    public double? PhrasePositionWhole => WholeAt(WebAudio.SongPosition());
    public double? PictureWhole => WholeAt(WebAudio.SongPicture());

    private double? WholeAt(double sample)
    {
        if (_recording is not { } recording || sample < 0) return null;
        var length = recording.Main.TimelineSamples;
        if (length > 0 && sample >= length) sample = _loop ? sample % length : length;
        return recording.Phrase.WholeAt(sample / WaveRenderer.SampleRate);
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

    private static readonly short[] Accented = ClickTrackRenderer.ClickSamples(true), Plain = ClickTrackRenderer.ClickSamples(false);

    public void ClickIn(double seconds, bool accent) => WebAudio.ClickIn(accent ? Accented : Plain, seconds);

    public void CancelClicks() => WebAudio.StopClicks();
}
