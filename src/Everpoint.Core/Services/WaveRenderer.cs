using Everpoint.Core.Contracts;
using Everpoint.Core.Sound;

namespace Everpoint.Core.Services;

/// <summary>
/// <see cref="IAudioPlayer"/> that doesn't make a sound itself but "records" what an element plays
/// into samples / a WAV file (16-bit mono PCM). The tone comes from an <see cref="Sound.Instrument"/>
/// (acoustic by default): a plucked string synthesised with the Karplus–Strong algorithm.
/// Usage: <c>element.Play(renderer); var wav = renderer.ToWav();</c>
/// </summary>
public sealed class WaveRenderer : IAudioPlayer
{
    public const int SampleRate = 44_100;

    /// <summary>Delay between strings when a chord is strummed.</summary>
    private const int StrumMs = 30;

    private readonly List<float> _mix = [];
    private int _cursor; // where the next PlayTone / PlayTogether starts, in samples
    private readonly Random _random;

    public WaveRenderer(int seed = 12345, Instrument? instrument = null)
    {
        _random = new Random(seed);
        Instrument = instrument ?? new SteelAcoustic();
    }

    public Instrument Instrument { get; }

    /// <summary>Length of the timeline (without ringing tails), in milliseconds.</summary>
    public int DurationMs => (int)(_cursor * 1000L / SampleRate);

    public void PlayTone(double frequency, int durationMs)
    {
        Pluck(frequency, _cursor);
        _cursor += ToSamples(durationMs);
    }

    public void PlayTone(double frequency, int durationMs, Model.Articulation articulation)
    {
        Pluck(frequency, _cursor, articulation, durationMs / 1000.0);
        _cursor += ToSamples(durationMs);
    }

    public void PlayTogether(IEnumerable<double> frequencies, int durationMs, Model.Articulation articulation)
    {
        var offset = 0;
        foreach (var f in frequencies)
        {
            Pluck(f, _cursor + offset, articulation, durationMs / 1000.0);
            offset += ToSamples(StrumMs);
        }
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
        var full = new float[Math.Max(_mix.Count, _cursor)];
        _mix.CopyTo(full);
        Instrument.Process(full); // the "amp": drive, cabinet… on all notes together

        float[] mix;
        if (loop && _cursor > 0)
        {
            mix = new float[_cursor];
            for (var i = 0; i < full.Length; i++) mix[i % _cursor] += full[i];
        }
        else
        {
            mix = full;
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

    private void Pluck(double frequency, int start, Model.Articulation? articulation = null, double noteSeconds = 0)
    {
        if (frequency <= 0) return;
        var note = Instrument.Pluck(frequency, _random, articulation, noteSeconds);
        EnsureLength(start + note.Length);
        for (var n = 0; n < note.Length; n++) _mix[start + n] += note[n];
    }

    private void EnsureLength(int length)
    {
        while (_mix.Count < length) _mix.Add(0f);
    }
}
