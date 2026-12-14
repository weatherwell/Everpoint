namespace Everpoint.App.Services;

/// <summary>The metronome on its own (not inside a phrase): OpenAL on the desktop, Web Audio in the browser.</summary>
public interface IMetronome
{
    bool IsRunning { get; }

    /// <param name="beatsPerBar">4 or 3 = accent on beat one; 0 = every click the same.</param>
    void Start(int bpm, int beatsPerBar = 4);

    void Stop();
}
