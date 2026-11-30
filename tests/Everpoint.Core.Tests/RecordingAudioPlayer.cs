using Everpoint.Core.Contracts;

namespace Everpoint.Core.Tests;

/// <summary>Silent player that records what it was asked to play.</summary>
public sealed class RecordingAudioPlayer : IAudioPlayer
{
    public List<double> Tones { get; } = [];
    public List<IReadOnlyList<double>> Together { get; } = [];

    public void PlayTone(double frequency, int durationMs) => Tones.Add(frequency);

    public void PlayTogether(IEnumerable<double> frequencies, int durationMs) => Together.Add(frequencies.ToList());
}
