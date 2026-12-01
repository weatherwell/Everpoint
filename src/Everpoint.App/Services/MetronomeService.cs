using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>Plays and loops a minute-long click track; restarting with a new tempo is instant.</summary>
public sealed class MetronomeService : IDisposable
{
    private readonly WavPlayer _player = new("metronome");
    private int _bpm;
    private int _beatsPerBar = 4;

    public MetronomeService() =>
        _player.Finished += (_, _) => { if (IsRunning) Start(_bpm, _beatsPerBar); }; // loop

    public bool IsRunning { get; private set; }

    /// <param name="beatsPerBar">4 or 3 = accent on beat one; 0 = every click the same.</param>
    public void Start(int bpm, int beatsPerBar = 4)
    {
        _bpm = bpm;
        _beatsPerBar = beatsPerBar;
        IsRunning = true;
        _player.Play(ClickTrackRenderer.Render(bpm, beatsPerBar: beatsPerBar));
        Logger.Info($"Metronome {bpm} BPM, {(beatsPerBar == 0 ? "no accents" : $"{beatsPerBar}/4")}");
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
