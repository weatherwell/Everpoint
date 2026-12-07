using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;

namespace Everpoint.App.Services;

/// <summary>What the view model needs from sound — so tests can check playback logic with a fake.</summary>
public interface ISoundService
{
    Instrument Instrument { get; set; }
    bool IsLowLatency { get; }

    void Play(IPlayable element);

    /// <param name="clicks">Metronome inside the phrase: null = none, false = even clicks, true = first beat accented.</param>
    Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null);
    /// <summary>
    /// Carries on with a changed phrase (another tempo or tone) from the same place in the music.
    /// By default it simply starts the new phrase where the old one is.
    /// </summary>
    Task ChangePhraseAsync(Phrase phrase, bool loop, bool paused, bool? clicks) =>
        PlayPhraseAsync(phrase, loop, (PhrasePositionWhole ?? 0) % Math.Max(phrase.Length, 1e-6), paused, clicks);

    void PausePhrase();
    void ResumePhrase();
    void StopPhrase();
    void SeekPhrase(double whole);

    /// <summary>Plays a count-in (clicks) and completes exactly when it is over, so the phrase can start on the beat.</summary>
    Task PlayCountInAsync(double bpm, int beats);

    bool IsPhrasePlaying { get; }
    bool IsPhrasePaused { get; }

    /// <summary>Position of the phrase being played, in whole notes from its start.</summary>
    double? PhrasePositionWhole { get; }
}
