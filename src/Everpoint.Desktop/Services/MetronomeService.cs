using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>Metronome: one bar of clicks looped by the audio engine — sample-exact and instant to restart.</summary>
public sealed class MetronomeService : IMetronome, IDisposable
{
    private readonly AudioEngine.Channel? _channel;
    private readonly WavPlayer _fallback = new("metronome");
    private int _bpm;
    private int _beatsPerBar = 4;

    public MetronomeService(AudioEngine? engine)
    {
        _channel = engine?.CreateChannel();
        if (_channel is null)
            _fallback.Finished += (_, _) => { if (IsRunning) Start(_bpm, _beatsPerBar); }; // loop a minute-long file
    }

    public bool IsRunning { get; private set; }

    /// <param name="beatsPerBar">4 or 3 = accent on beat one; 0 = every click the same.</param>
    public void Start(int bpm, int beatsPerBar = 4)
    {
        _bpm = bpm;
        _beatsPerBar = beatsPerBar;
        IsRunning = true;
        if (_channel is not null) _channel.Play(ClickTrackRenderer.RenderLoop(bpm, beatsPerBar), loop: true);
        else _fallback.Play(ClickTrackRenderer.Render(bpm, beatsPerBar: beatsPerBar));
        Logger.Info($"Metronome {bpm} BPM, {(beatsPerBar == 0 ? "no accents" : $"{beatsPerBar}/4")}");
    }

    public void Stop()
    {
        IsRunning = false;
        _channel?.Stop();
        _fallback.Stop();
    }

    public void Dispose()
    {
        IsRunning = false;
        _channel?.Dispose();
        _fallback.Dispose();
    }
}
