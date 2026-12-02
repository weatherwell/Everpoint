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

    Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false);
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
