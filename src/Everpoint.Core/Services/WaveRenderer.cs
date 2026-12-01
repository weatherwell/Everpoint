using Everpoint.Core.Contracts;

namespace Everpoint.Core.Services;

/// <summary>
/// <see cref="IAudioPlayer"/> that doesn't make a sound itself but "records" what an element plays
/// into a WAV file (16-bit mono PCM). The tone is a plucked string synthesised with the
/// Karplus–Strong algorithm, so it sounds roughly like a guitar.
/// Usage: <c>element.Play(renderer); var wav = renderer.ToWav();</c>
/// </summary>
public sealed class WaveRenderer : IAudioPlayer
{
    public const int SampleRate = 44_100;

    /// <summary>How long a plucked note keeps ringing after the next one starts.</summary>
    private const double RingSeconds = 1.6;

    /// <summary>Delay between strings when a chord is strummed.</summary>
    private const int StrumMs = 30;

    private readonly List<float> _mix = [];
    private int _cursor; // where the next PlayTone / PlayTogether starts, in samples
    private readonly Random _random;

    public WaveRenderer(int seed = 12345) => _random = new Random(seed);

    /// <summary>Length of the timeline (without ringing tails), in milliseconds.</summary>
    public int DurationMs => (int)(_cursor * 1000L / SampleRate);

    public void PlayTone(double frequency, int durationMs)
    {
        Pluck(frequency, _cursor);
        _cursor += ToSamples(durationMs);
    }

    public void PlayTogether(IEnumerable<double> frequencies, int durationMs)
    {
        var offset = 0;
        foreach (var f in frequencies)
        {
            Pluck(f, _cursor + offset);
            offset += ToSamples(StrumMs);
        }
        _cursor += ToSamples(durationMs);
    }

    public void Rest(int durationMs) => _cursor += ToSamples(durationMs);

    /// <summary>Complete WAV file (RIFF header + data).</summary>
    /// <summary>
    /// 16-bit samples. With <paramref name="loop"/> the result is exactly as long as the timeline and the
    /// ringing tail after the end is folded back onto the start, so the loop plays seamlessly.
    /// </summary>
    public short[] ToSamples(bool loop = false)
    {
        float[] mix;
        if (loop && _cursor > 0)
        {
            mix = new float[_cursor];
            for (var i = 0; i < _mix.Count; i++) mix[i % _cursor] += _mix[i];
        }
        else
        {
            mix = new float[Math.Max(_mix.Count, _cursor)];
            _mix.CopyTo(mix);
        }

        var peak = mix.Length == 0 ? 0f : mix.Max(Math.Abs);
        var gain = peak > 0.9f ? 0.9f / peak : 1f; // normalise only if it would clip
        var samples = new short[mix.Length];
        for (var i = 0; i < mix.Length; i++)
            samples[i] = (short)Math.Clamp(mix[i] * gain * short.MaxValue, short.MinValue, short.MaxValue);
        return samples;
    }

    public byte[] ToWav()
    {
        var samples = ToSamples();
        return Wav.Encode(samples);
    }

    private static int ToSamples(int ms) => (int)(ms * (long)SampleRate / 1000);

    /// <summary>Karplus–Strong: a burst of noise in a delay line, averaged each pass = a decaying string.</summary>
    private void Pluck(double frequency, int start)
    {
        if (frequency <= 0) return;
        var period = Math.Max(2, (int)Math.Round(SampleRate / frequency));
        var buffer = new float[period];
        for (var i = 0; i < period; i++) buffer[i] = (float)(_random.NextDouble() * 2 - 1);

        var total = (int)(SampleRate * RingSeconds);
        EnsureLength(start + total);
        const float decay = 0.996f, volume = 0.35f;
        var fadeFrom = total - SampleRate / 10; // short fade-out so the tail ends cleanly
        for (var n = 0; n < total; n++)
        {
            var i = n % period;
            var next = buffer[(i + 1) % period];
            var sample = buffer[i];
            buffer[i] = decay * 0.5f * (sample + next);
            var fade = n < fadeFrom ? 1f : (float)(total - n) / (total - fadeFrom);
            _mix[start + n] += sample * volume * fade;
        }
    }

    private void EnsureLength(int length)
    {
        while (_mix.Count < length) _mix.Add(0f);
    }
}
