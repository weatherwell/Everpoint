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
    public byte[] ToWav()
    {
        var length = Math.Max(_mix.Count, _cursor);
        var peak = _mix.Count == 0 ? 0f : _mix.Max(Math.Abs);
        var gain = peak > 0.9f ? 0.9f / peak : 1f; // normalise only if it would clip

        using var ms = new MemoryStream(44 + length * 2);
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + length * 2);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);                 // fmt chunk size
        w.Write((short)1);           // PCM
        w.Write((short)1);           // mono
        w.Write(SampleRate);
        w.Write(SampleRate * 2);     // byte rate
        w.Write((short)2);           // block align
        w.Write((short)16);          // bits per sample
        w.Write("data"u8);
        w.Write(length * 2);
        for (var i = 0; i < length; i++)
        {
            var s = i < _mix.Count ? _mix[i] * gain : 0f;
            w.Write((short)Math.Clamp(s * short.MaxValue, short.MinValue, short.MaxValue));
        }
        w.Flush();
        return ms.ToArray();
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
