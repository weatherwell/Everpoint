namespace Everpoint.Core.Contracts;

/// <summary>
/// Plays tones. The library only describes *what* to play; the app decides *how*
/// (real audio in the UI, a silent recorder in tests).
/// </summary>
public interface IAudioPlayer
{
    /// <summary>Plays one tone. Successive calls are played one after another.</summary>
    void PlayTone(double frequency, int durationMs);

    /// <summary>Plays several tones at the same time.</summary>
    void PlayTogether(IEnumerable<double> frequencies, int durationMs);

    /// <summary>Silence (a rest in a melody). Default: nothing to do for players that don't track time.</summary>
    void Rest(int durationMs) { }
}
