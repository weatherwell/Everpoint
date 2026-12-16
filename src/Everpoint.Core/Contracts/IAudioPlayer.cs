using Everpoint.Core.Model;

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

    /// <summary>A tone with a bend and/or vibrato. Default: plays it plain.</summary>
    void PlayTone(double frequency, int durationMs, Articulation articulation) => PlayTone(frequency, durationMs);

    /// <summary>Several tones together, bent and/or with vibrato. Default: plays them plain.</summary>
    void PlayTogether(IEnumerable<double> frequencies, int durationMs, Articulation articulation) =>
        PlayTogether(frequencies, durationMs);

    /// <summary>
    /// Notes started together (a single note or a chord) with their strings, hold times and playing styles,
    /// then advance by <paramref name="durationMs"/>. Default: plays them plainly.
    /// </summary>
    void PlayNotes(IReadOnlyList<PlayedNote> notes, int durationMs)
    {
        var articulation = notes.Select(n => n.Technique).FirstOrDefault(t => t is { IsNone: false });
        var freqs = notes.Select(n => n.Frequency).ToList();
        switch (freqs.Count)
        {
            case 0: Rest(durationMs); break;
            case 1 when articulation is { IsNone: false }: PlayTone(freqs[0], durationMs, articulation); break;
            case 1: PlayTone(freqs[0], durationMs); break;
            default:
                if (articulation is { IsNone: false }) PlayTogether(freqs, durationMs, articulation);
                else PlayTogether(freqs, durationMs);
                break;
        }
    }

    /// <summary>Silence (a rest in a melody). Default: nothing to do for players that don't track time.</summary>
    void Rest(int durationMs) { }
}
