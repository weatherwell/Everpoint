using Everpoint.Core.Contracts;
using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>
/// Plays any <see cref="IPlayable"/>: renders it to a WAV with <see cref="WaveRenderer"/> and plays it.
/// A new sound stops the previous one (the metronome has its own player and keeps going).
/// </summary>
public sealed class SoundService : IDisposable
{
    private readonly WavPlayer _player = new("notes");

    public void Play(IPlayable element)
    {
        var renderer = new WaveRenderer(seed: Environment.TickCount);
        element.Play(renderer);
        _player.Play(renderer.ToWav());
    }

    public void Stop() => _player.Stop();

    public void Dispose() => _player.Dispose();
}
