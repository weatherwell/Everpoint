namespace Everpoint.App.Services;

/// <summary>The metronome on its own (not inside a phrase): OpenAL on the desktop, Web Audio in the browser.</summary>
public interface IMetronome
{
    bool IsRunning { get; }

    /// <param name="beatsPerBar">4 or 3 = accent on beat one; 0 = every click the same.</param>
    void Start(int bpm, int beatsPerBar = 4);

    void Stop();

    /// <summary>One click in so many seconds: the metronome over a recording, which keeps its own time.</summary>
    void ClickIn(double seconds, bool accent) { }

    /// <summary>The clicks set but not yet heard are dropped (the recording paused or jumped).</summary>
    void CancelClicks() { }
}
