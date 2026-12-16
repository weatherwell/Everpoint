using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.Core.Sound;

/// <summary>
/// The way of one plucked string through slides: the finger never leaves it, so several notes written one after
/// another are one sound whose pitch flows from each to the next. Also the slides that start or end nowhere.
/// Semitones are counted from the note that was plucked; times in seconds from the pluck.
/// </summary>
public sealed class PitchPath
{
    /// <summary>One written note on the way.</summary>
    private sealed class Part(double at, double seconds, double semitones, Articulation? technique)
    {
        public double At { get; } = at;
        public double Seconds { get; } = seconds;
        public double Semitones { get; } = semitones;
        public Articulation? Technique { get; } = technique;

        public double EnterFrom, EnterSeconds; // a slide into it out of nowhere
        public double LeaveAt = double.MaxValue, LeaveSeconds, LeaveTo; // a slide out of it
        public bool Fades; // … into nowhere

        public double ShiftAt(double t)
        {
            var shift = Semitones + (Technique?.ShiftAt(t - At, Math.Max(Seconds, 0.3)) ?? 0);
            if (t - At < EnterSeconds) shift += EnterFrom * (1 - Smooth((t - At) / EnterSeconds));
            if (t > LeaveAt) shift += (LeaveTo - shift) * Smooth((t - LeaveAt) / LeaveSeconds);
            return shift;
        }
    }

    private readonly List<Part> _parts = [];

    public PitchPath(double seconds, Articulation? technique) => _parts.Add(new Part(0, seconds, 0, technique));

    private Part Last => _parts[^1];

    /// <summary>When the last note on the way ends.</summary>
    public double Seconds => Last.At + Last.Seconds;

    /// <summary>The pitch of the last note, in semitones from the plucked one.</summary>
    public double Semitones => Last.Semitones;

    /// <summary>The first note is reached from <paramref name="semitones"/> away (−4 = from below).</summary>
    public void EnterFrom(double semitones)
    {
        _parts[0].EnterFrom = semitones;
        _parts[0].EnterSeconds = Math.Min(0.14, Last.Seconds * 0.5);
    }

    /// <summary>The last note flows to another pitch and arrives there at <paramref name="arrive"/>.</summary>
    public void GlideTo(double semitones, double arrive)
    {
        var seconds = Math.Min(0.07 + 0.015 * Math.Abs(semitones - Last.Semitones), 0.2);
        seconds = Math.Max(0.01, Math.Min(seconds, (arrive - Last.At) * 0.5));
        Last.LeaveAt = arrive - seconds;
        Last.LeaveSeconds = seconds;
        Last.LeaveTo = semitones;
    }

    /// <summary>Slides on to the next note without plucking it: it sounds from <paramref name="at"/>.</summary>
    public void SlideTo(double semitones, double at, double seconds, Articulation? technique)
    {
        GlideTo(semitones, at);
        _parts.Add(new Part(at, seconds, semitones, technique));
    }

    /// <summary>The last note slides away and dies: −1 = down towards the headstock, 1 = up towards the body.</summary>
    public void LeaveToNowhere(int direction)
    {
        var seconds = Math.Min(0.3, Last.Seconds * 0.5);
        Last.LeaveAt = Last.At + Last.Seconds - seconds;
        Last.LeaveSeconds = seconds;
        Last.LeaveTo = Last.Semitones + 7 * Math.Sign(direction);
        Last.Fades = true;
    }

    /// <summary>Semitones from the plucked pitch at a moment.</summary>
    public double ShiftAt(double t)
    {
        var i = _parts.Count - 1;
        while (i > 0 && _parts[i].At > t) i--;
        return _parts[i].ShiftAt(t);
    }

    /// <summary>
    /// How loud the sound is along the way. A note reached by a slide is softer than a hammered-on one, however fast the
    /// run; after a long note, when the string has nearly died away, it is still heard. A slide to nowhere fades out.
    /// </summary>
    public void Shape(float[] samples)
    {
        const int rate = WaveRenderer.SampleRate;
        if (_parts.Count > 1) RemoveOffset(samples); // it outlives the tone, and would be raised together with it
        var plucked = Math.Max(Loudness(samples, 0, rate / 20), 1e-6);
        var gain = 1.0;
        for (var i = 0; i < _parts.Count; i++)
        {
            var part = _parts[i];
            var leave = (int)Math.Min(part.LeaveAt * rate, samples.Length);
            var until = i + 1 < _parts.Count ? Math.Min((int)(_parts[i + 1].At * rate), samples.Length) : samples.Length;
            var next = gain;
            if (i + 1 < _parts.Count && leave < samples.Length)
            {
                var now = Math.Max(Loudness(samples, leave - rate / 40, rate / 40), 1e-9);
                next = Math.Min(Math.Clamp(now * gain * 0.85, plucked * 0.3, plucked * 0.5) / now, 5000);
            }
            for (var n = (int)(part.At * rate); n < until; n++)
            {
                var g = gain;
                if (n > leave)
                {
                    var s = Smooth((n / (double)rate - part.LeaveAt) / part.LeaveSeconds);
                    g = part.Fades ? gain * (1 - 0.9 * s) : gain + (next - gain) * s;
                }
                samples[n] *= (float)g;
            }
            gain = next;
        }
    }

    /// <summary>Takes out everything slower than any note (below ~30 Hz).</summary>
    private static void RemoveOffset(float[] samples)
    {
        const double k = 2 * Math.PI * 30 / WaveRenderer.SampleRate;
        var offset = 0.0;
        for (var n = 0; n < samples.Length; n++)
        {
            offset += k * (samples[n] - offset);
            samples[n] -= (float)offset;
        }
    }

    private static double Loudness(float[] samples, int from, int count)
    {
        from = Math.Max(from, 0);
        var to = Math.Min(from + count, samples.Length);
        var sum = 0.0;
        for (var n = from; n < to; n++) sum += samples[n] * samples[n];
        return Math.Sqrt(sum / Math.Max(to - from, 1));
    }

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }
}
