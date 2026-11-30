using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>Plays and loops a minute-long click track; restarting with a new tempo is instant.</summary>
public sealed class MetronomeService : IDisposable
{
    private readonly WavPlayer _player = new("metronome");
    private int _bpm;

    public MetronomeService() =>
        _player.Finished += (_, _) => { if (IsRunning) Start(_bpm); }; // loop

    public bool IsRunning { get; private set; }

    public void Start(int bpm)
    {
        _bpm = bpm;
        IsRunning = true;
        _player.Play(ClickTrackRenderer.Render(bpm));
        Logger.Info($"Metronome {bpm} BPM");
    }

    public void Stop()
    {
        IsRunning = false;
        _player.Stop();
    }

    public void Dispose()
    {
        IsRunning = false;
        _player.Dispose();
    }
}
