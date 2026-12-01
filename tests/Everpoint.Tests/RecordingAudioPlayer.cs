using Everpoint.Core.Contracts;

namespace Everpoint.Tests;

/// <summary>Silent player that records what it was asked to play.</summary>
public sealed class RecordingAudioPlayer : IAudioPlayer
{
    public List<double> Tones { get; } = [];
    public List<IReadOnlyList<double>> Together { get; } = [];

    public void PlayTone(double frequency, int durationMs) => Tones.Add(frequency);

    public void PlayTogether(IEnumerable<double> frequencies, int durationMs) => Together.Add(frequencies.ToList());

    public List<int> Rests { get; } = [];
    public void Rest(int durationMs) => Rests.Add(durationMs);
}
