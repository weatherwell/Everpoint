using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;

namespace Everpoint.App.Services;

/// <summary>
/// The band playing along: other tracks of the song, from which point of the song the played part starts
/// (in whole notes, for a part chosen with A–B) and how loud they are (1 = quietly under the part on the neck).
/// </summary>
/// <param name="MainMuted">Backing track: the part on the neck is not heard (you play it), only the others.</param>
/// <param name="Main">The whole part on the neck (not just the piece being played): the others are balanced against it.</param>
/// <param name="Gains">Each track's own level set in the menu, by track number (1 when missing).</param>
/// <param name="MainVolume">The level of the part on the neck (the metronome stays as it is).</param>
public sealed record BackingPart(IReadOnlyList<Everpoint.Core.Import.BackingTrack> Tracks, double FromWhole, float Volume = 1,
    bool MainMuted = false, Phrase? Main = null, IReadOnlyDictionary<int, float>? Gains = null, float MainVolume = 1);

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

    /// <summary>Other tracks of the song that play along with the phrases started from now on (null = none).</summary>
    void SetBacking(BackingPart? backing) { }

    /// <summary>
    /// The element as a WAV file, rendered off-line with the current tone; a phrase with the band given
    /// (and without your part when <see cref="BackingPart.MainMuted"/>), as it would be heard.
    /// </summary>
    Task<byte[]> RenderWavAsync(MusicElement element, BackingPart? backing = null) => Task.FromResult(Array.Empty<byte>());

    void PausePhrase();

    /// <summary>How loud all of it is, 0 to 1 (the settings' volume).</summary>
    void SetVolume(double volume) { }
    void ResumePhrase();
    void StopPhrase();
    void SeekPhrase(double whole);

    /// <summary>Plays a count-in (clicks) and completes exactly when it is over, so the phrase can start on the beat.</summary>
    Task PlayCountInAsync(double bpm, int beats);

    bool IsPhrasePlaying { get; }
    bool IsPhrasePaused { get; }

    /// <summary>Position of the phrase being played, in whole notes from its start.</summary>
    double? PhrasePositionWhole { get; }

    /// <summary>The same for the eye: what to show now so that it is seen together with its sound.</summary>
    double? PictureWhole => PhrasePositionWhole;
}
