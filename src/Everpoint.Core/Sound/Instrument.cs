using Everpoint.Core.Localization;
using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.Core.Sound;

/// <summary>
/// A guitar tone. Every instrument uses the same plucked-string synthesis (Karplus–Strong):
/// a short burst of noise circulates in a delay line one period long and is smoothed on every pass,
/// which is how a real string's sound dies away. Descendants change how the string is plucked
/// (brightness, pick position), how long it rings, and what happens to the whole mix afterwards
/// (an amp: drive, speaker cabinet).
/// </summary>
public abstract class Instrument
{
    public abstract string Name { get; }

    /// <summary>A name that never changes with the language: remembers the chosen tone between runs.</summary>
    public virtual string Id => GetType().Name;

    /// <summary>One-line description for a tooltip.</summary>
    public abstract string Description { get; }

    /// <summary>How long a note left to ring is heard, in seconds.</summary>
    public virtual double RingSeconds => 3;

    /// <summary>Seconds in which a low string's note falls by 60 dB; higher notes die away sooner.</summary>
    protected virtual double Sustain => 14;

    /// <summary>How quickly the bright overtones go (per second): a dull string loses them at once, a new one keeps them.</summary>
    protected virtual double Dullness => 3;

    /// <summary>Up to where (Hz) the pluck itself is bright: a fingertip is round, a pick sharp.</summary>
    protected virtual double PluckHz => 3200;

    /// <summary>How much of the pluck is the scrape of the pick (noise) rather than the string let go.</summary>
    protected virtual double Scrape => 0.62;

    /// <summary>Where the string is plucked, as a fraction of its length from the bridge (0.5 = middle, soft).</summary>
    protected virtual double PluckPosition => 0.18;

    /// <summary>A harmonic: how loud, and how much of the open-sounding string is left under it (a driven amp turns that into a growl).</summary>
    protected virtual (double Volume, double Under) Harmonics => (0.9, 0.15);

    public virtual float Volume => 0.3f;

    /// <summary>The sound of one plucked note at a frequency; with an articulation its pitch moves (bend, vibrato).</summary>
    public virtual float[] Pluck(double frequency, Random random, Articulation? articulation = null, double noteSeconds = 0,
        PluckOptions? options = null)
    {
        var o = options ?? PluckOptions.Normal;
        const int rate = WaveRenderer.SampleRate;
        var volume = Volume * (float)(o.Volume * (o.Harmonic > 1 ? Harmonics.Volume : 1));
        var loop = LoopFor(frequency, o.MaxFeedback);
        var excitation = Excite((int)Math.Ceiling(rate / frequency), random, o);

        if (Movement(articulation, noteSeconds, o) is { } shiftAt)
        {
            var seconds = Math.Max(noteSeconds, 0.3);
            var length = Math.Max((int)(rate * RingSeconds), (int)(rate * (seconds + 0.3)));
            var moving = Finish(RingMoving(frequency, excitation, shiftAt, loop, Heard(length, o)), length, volume);
            return o.Muted ? Mute(moving, frequency) : moving;
        }

        // a long note (a whole note, or one tied over the bar line) keeps sounding for as long as it is held,
        // dying away naturally, instead of being cut off after the usual ring time
        var held = Math.Min(o.StopsAt ?? noteSeconds, 16);
        var total = (int)(rate * (o.Muted ? Math.Min(RingSeconds, MutedSeconds) : Math.Max(RingSeconds, held + 0.15)));
        var made = Heard(total, o);
        // a string swings in two directions, up and down and sideways, very slightly out of tune with each other:
        // the sound breathes a little as it dies away
        var string1 = Ring(frequency, excitation, loop, made);
        var string2 = Ring(frequency * 1.0006, excitation, (loop.Gain * loop.Gain, loop.Smooth), made);
        for (var n = 0; n < string1.Length; n++) string1[n] = string1[n] * 0.7f + string2[n] * 0.3f;
        var output = Finish(string1, total, volume);
        return o.Muted ? Mute(output, frequency) : output;
    }

    /// <summary>What one way round the string does to its sound: how much is left, and how much of each sample is smoothed into the next.</summary>
    private (float Gain, float Smooth) LoopFor(double frequency, double maxFeedback)
    {
        var sustain = Sustain * Math.Pow(110 / Math.Max(frequency, 60), 0.6);
        var gain = Math.Min(Math.Exp(-6.9 / (sustain * frequency)), maxFeedback);
        // the overtones around 3 kHz go at the same speed on every string (as far as smoothing two samples can do it)
        var loss = Math.Min(Dullness / (frequency * (1 - Math.Cos(2 * Math.PI * 3000 / WaveRenderer.SampleRate))), 0.25);
        return ((float)gain, (float)(0.5 - Math.Sqrt(0.25 - loss)));
    }

    /// <summary>
    /// One period of the string as it is let go: two kinks running apart from where the pick was, and the pick's scrape;
    /// rounded by how soft the pick is. Always equally loud. A harmonic keeps only the overtones that have a still
    /// point under the finger, with a little of the rest.
    /// </summary>
    private float[] Excite(int period, Random random, PluckOptions o)
    {
        var shift = Math.Clamp((int)(period * (o.PluckPosition ?? PluckPosition) * (0.92 + 0.16 * random.NextDouble())), 1, period - 1);
        var noise = new double[period];
        for (var i = 0; i < period; i++) noise[i] = (random.NextDouble() * 2 - 1) * 1.73 * Scrape;
        noise[period / 8] += Math.Sqrt(period) * (1 - Scrape);

        var pluck = new double[period];
        var mean = 0.0;
        for (var i = 0; i < period; i++) mean += pluck[i] = noise[i] - 0.9 * noise[(i + shift) % period];
        mean /= period;

        var k = 1 - Math.Exp(-2 * Math.PI * PluckHz * (o.Harmonic > 1 ? 2 : 1) * o.Brightness / WaveRenderer.SampleRate);
        var smooth = 0.0;
        for (var i = -period; i < period; i++) // twice round: the end joins the beginning
        {
            smooth += k * (pluck[(i + period) % period] - mean - smooth);
            if (i >= 0) noise[i] = smooth;
        }

        if (o.Harmonic > 1)
        {
            var under = o.LetsThrough ? 1.4 : Harmonics.Under * o.Under;
            for (var i = 0; i < period; i++)
            {
                var sum = 0.0;
                for (var part = 0; part < o.Harmonic; part++) sum += noise[(i + part * period / o.Harmonic) % period];
                pluck[i] = sum / o.Harmonic;
            }
            var (loudOwn, loudAll) = (Loudness(pluck), Loudness(noise));
            for (var i = 0; i < period; i++) noise[i] = pluck[i] / loudOwn + noise[i] / loudAll * under;
        }

        var scale = 0.5 / Loudness(noise);
        return [.. noise.Select(v => (float)(v * scale))];
    }

    private static double Loudness(double[] x)
    {
        var sum = 1e-12;
        foreach (var v in x) sum += v * v;
        return Math.Sqrt(sum / x.Length);
    }

    private const int Before = 8; // room for the samples before the start

    /// <summary>The pluck, with its own end written before it as if it had been going round already.</summary>
    private static float[] Start(float[] excitation, int made)
    {
        var y = new float[made + Before];
        var period = excitation.Length;
        for (var i = 0; i < Math.Min(Before + period, y.Length); i++) y[i] = excitation[((i - Before) % period + period) % period];
        return y;
    }

    /// <summary>
    /// The string ringing at a steady pitch. The loop is exactly as long as the note asks for, also between two samples
    /// (four neighbours weighed by a curve through them), or high notes would be audibly out of tune.
    /// </summary>
    private static float[] Ring(double frequency, float[] excitation, (float Gain, float Smooth) loop, int made)
    {
        var y = Start(excitation, made);
        var delay = WaveRenderer.SampleRate / frequency - loop.Smooth;
        var whole = (int)delay;
        var (a, b, c, d) = Weights((float)(delay - whole));
        // the curve and the smoothing in one: five neighbours
        float g = loop.Gain, s = loop.Smooth, r = 1 - s;
        float w0 = g * r * a, w1 = g * (r * b + s * a), w2 = g * (r * c + s * b), w3 = g * (r * d + s * c), w4 = g * s * d;
        for (var n = Before + excitation.Length; n < y.Length; n++)
        {
            var i = n - whole;
            y[n] = w0 * y[i + 1] + w1 * y[i] + w2 * y[i - 1] + w3 * y[i - 2] + w4 * y[i - 3];
        }
        return y;
    }

    /// <summary>Weights of four neighbouring samples (one later, the two around, one earlier) for a point between the middle two.</summary>
    private static (float, float, float, float) Weights(float x) =>
        (-x * (x - 1) * (x - 2) / 6, (x + 1) * (x - 1) * (x - 2) / 2, -(x + 1) * x * (x - 2) / 2, (x + 1) * x * (x - 1) / 6);

    /// <summary>Cuts what stood before the start, sets the volume, rounds the very first moment and lets the end fade.</summary>
    private static float[] Finish(float[] y, int total, float volume)
    {
        var output = new float[y.Length - Before];
        const int touch = WaveRenderer.SampleRate / 1500;
        var fade = Math.Min(WaveRenderer.SampleRate / 2, total / 4);
        var fadeFrom = total - fade;
        for (var n = 0; n < output.Length; n++)
        {
            var v = y[n + Before] * volume;
            if (n < touch) v *= (n + 1) / (float)touch;
            if (n >= fadeFrom) v *= (float)(total - n) / fade;
            output[n] = v;
        }
        return output;
    }

    /// <summary>
    /// How much of a note <paramref name="total"/> samples long has to be made: one that will be damped anyway
    /// (a sixteenth in a fast run) only up to there, not its whole ring.
    /// </summary>
    protected static int Heard(int total, PluckOptions options)
    {
        if (options.StopsAt is not { } stops) return total;
        const double margin = 0.02 + WaveRenderer.ReleaseSeconds; // the note's end is not a cut either
        return Math.Min(total, (int)(WaveRenderer.SampleRate * (Math.Max(stops, 0.012) + margin)));
    }

    /// <summary>The pitch over time (semitones at a second) of a note that bends, shakes or slides; null = it stays.</summary>
    protected static Func<double, double>? Movement(Articulation? articulation, double noteSeconds, PluckOptions options)
    {
        if (options.Path is { } path) return path.ShiftAt;
        if (articulation is not { IsNone: false } a) return null;
        var length = Math.Max(noteSeconds, 0.3);
        return t => a.ShiftAt(t, length);
    }

    /// <summary>A moving pitch is worked out once in so many samples (a third of a millisecond) and runs straight in between.</summary>
    protected const int MovementStep = 16;

    /// <summary>How long a palm-muted note is heard at all.</summary>
    protected const double MutedSeconds = 0.45;

    /// <summary>
    /// Palm mute: the side of the hand on the strings by the bridge kills the overtones at once and the note itself
    /// within a fraction of a second, leaving a dark "chug". A two-pole low-pass just above the lowest harmonics and
    /// a fast decay.
    /// </summary>
    private static float[] Mute(float[] output, double frequency)
    {
        var rate = WaveRenderer.SampleRate;
        var length = Math.Min(output.Length, (int)(rate * MutedSeconds));
        var cutoff = Math.Max(400, frequency * 1.8); // closed a little further: less of the open string gets through
        var k = (float)(1 - Math.Exp(-2 * Math.PI * cutoff / rate));
        float low1 = 0, low2 = 0;
        var muted = new float[length];
        for (var n = 0; n < length; n++)
        {
            low1 += k * (output[n] - low1);
            low2 += k * (low1 - low2);
            var t = n / (double)rate;
            var envelope = Math.Exp(-t / 0.065) * (n > length - rate / 50 ? (length - n) / (rate / 50.0) : 1);
            // the filter takes the bright attack out, but a chug is played hard: a punch in the first hundredths of a
            // second and the pick's click on top, then it dies away fast
            var punch = 1 + 0.9 * Math.Exp(-t / 0.012);
            muted[n] = (float)(low2 * envelope * punch * 2.3 + output[n] * 0.3 * Math.Exp(-t / 0.003));
        }
        return muted;
    }

    /// <summary>
    /// A note on a known string (0 = low E … 5 = high E; −1 = unknown). The tones sound the same on every string.
    /// </summary>
    public virtual float[] Pluck(double frequency, Random random, Articulation? articulation, double noteSeconds,
        PluckOptions? options, int stringIndex) => Pluck(frequency, random, articulation, noteSeconds, options);

    /// <summary>A dead ("x") note: a short muted click of string noise, no pitch.</summary>
    public float[] Thump(Random random, double volumeScale = 1)
    {
        var rate = WaveRenderer.SampleRate;
        var total = rate * 45 / 1000;
        var output = new float[total];
        var smooth = 0.0;
        for (var n = 0; n < total; n++)
        {
            smooth += 0.25 * (random.NextDouble() * 2 - 1 - smooth);
            output[n] = (float)(smooth * Math.Exp(-n / (total / 5.0)) * Volume * 1.6 * volumeScale);
        }
        return output;
    }

    /// <summary>
    /// The same string while its length changes: a shorter loop is a higher note, exactly what pushing a string sideways
    /// or sliding along it does.
    /// </summary>
    private static float[] RingMoving(double frequency, float[] excitation, Func<double, double> shiftAt, (float Gain, float Smooth) loop, int made)
    {
        const int rate = WaveRenderer.SampleRate;
        var y = Start(excitation, made);
        var start = Before + excitation.Length;

        double DelayAt(int n) => rate / (frequency * Math.Pow(2, shiftAt((n - Before) / (double)rate) / 12)) - loop.Smooth;

        double delay = DelayAt(start), step = 0;
        float g = loop.Gain, s = loop.Smooth, before = y[start - 1];
        for (var n = start; n < y.Length; n++, delay += step)
        {
            if ((n - start) % MovementStep == 0) step = (DelayAt(n + MovementStep) - delay) / MovementStep;
            var whole = (int)delay;
            var i = n - whole;
            float now = 0;
            if (i >= 2) // a slide from below starts with a loop longer than the pluck: nothing has come round yet
            {
                var (a, b, c, d) = Weights((float)(delay - whole));
                now = a * y[i + 1] + b * y[i] + c * y[i - 1] + d * y[i - 2];
            }
            y[n] = g * ((1 - s) * now + s * before);
            before = now;
        }
        return y;
    }

    /// <summary>Effects on the finished mix (all notes together, like an amplifier).</summary>
    public void Process(float[] mix) => Process(mix, new AmpState());

    /// <summary>
    /// The same on one piece of a longer sound: <paramref name="state"/> carries the filters from the previous piece
    /// over to this one, so a sound processed piece by piece (while it plays) is the same as processed whole. Default: none.
    /// </summary>
    public virtual void Process(Span<float> mix, AmpState state) { }

    public override string ToString() => Name;

    /// <summary>All tones, in the order shown in the menu.</summary>
    public static IReadOnlyList<Instrument> All { get; } =
        [new SteelAcoustic(), new NylonGuitar(), new CleanElectric(), new OverdriveElectric(), new DistortionElectric(), new SynthLead()];

    /// <summary>The tones offered in the app.</summary>
    public static IReadOnlyList<Instrument> Available => All;

    /// <summary>One-pole low-pass filter (a speaker cabinet cuts the fizzy top end).</summary>
    protected static void LowPass(float[] mix, double cutoffHz)
    {
        var y = 0f;
        LowPass(mix, cutoffHz, ref y);
    }

    /// <summary>The same filter continuing from its last output <paramref name="y"/>.</summary>
    protected static void LowPass(Span<float> mix, double cutoffHz, ref float y)
    {
        var a = (float)(1 - Math.Exp(-2 * Math.PI * cutoffHz / WaveRenderer.SampleRate));
        for (var i = 0; i < mix.Length; i++) mix[i] = y += a * (mix[i] - y);
    }
}

/// <summary>Steel-string acoustic: bright pick attack, medium sustain, the wooden body's own low resonances.</summary>
public sealed class SteelAcoustic : Instrument
{
    public override string Name => CoreText.Instrument_Acoustic;
    public override string Description => CoreText.InstrumentInfo_Acoustic;

    private static readonly Biquad[] Body =
        [Biquad.HighPass(65), Biquad.Peak(105, 2.2, 4), Biquad.Peak(210, 2.5, 3.5), Biquad.Peak(420, 1.5, -2.5), Biquad.Peak(4800, 0.8, 3)];

    public override void Process(Span<float> mix, AmpState state) => state.Run(mix, Body);
}

/// <summary>Classical guitar: nylon strings plucked with fingers — darker, rounder, shorter.</summary>
public sealed class NylonGuitar : Instrument
{
    public override string Name => CoreText.Instrument_Nylon;
    public override string Description => CoreText.InstrumentInfo_Nylon;
    public override double RingSeconds => 2.4;
    public override float Volume => 0.25f;
    protected override double Sustain => 8;
    protected override double Dullness => 7;
    protected override double PluckHz => 1100;
    protected override double Scrape => 0.55;
    protected override double PluckPosition => 0.3;

    private static readonly Biquad[] Body =
        [Biquad.HighPass(60), Biquad.Peak(98, 2, 4.5), Biquad.Peak(195, 2.2, 4), Biquad.Peak(390, 1.5, 1.5), Biquad.LowPass(7000)];

    public override void Process(Span<float> mix, AmpState state) => state.Run(mix, Body);
}

/// <summary>Electric guitar through a clean amp: long sustain, smooth top, a touch of warmth.</summary>
public sealed class CleanElectric : Instrument
{
    public override string Name => CoreText.Instrument_Clean;
    public override string Description => CoreText.InstrumentInfo_Clean;
    public override double RingSeconds => 4;
    protected override double Sustain => 25;
    protected override double Dullness => 2.5;
    protected override double PluckHz => 2400;
    protected override double Scrape => 0.55;
    protected override double PluckPosition => 0.14;

    private static readonly Biquad[] Speaker = [Biquad.HighPass(75), Biquad.Peak(400, 0.8, -2), Biquad.Peak(2500, 0.9, 3), Biquad.LowPass(5500)];

    public override void Process(Span<float> mix, AmpState state)
    {
        for (var i = 0; i < mix.Length; i++) mix[i] = MathF.Tanh(mix[i] * 1.5f) / 1.5f; // valve warmth
        state.Run(mix, Speaker);
    }
}

/// <summary>Electric guitar through a driven amp: compressed, sustaining, harmonically rich, the single notes still sing.</summary>
public sealed class OverdriveElectric : Instrument
{
    public override string Name => CoreText.Instrument_Overdrive;
    public override string Description => CoreText.InstrumentInfo_Overdrive;
    public override double RingSeconds => 4;
    protected override double Sustain => 30;
    protected override double Dullness => 3;
    protected override double PluckHz => 2800;
    protected override double Scrape => 0.55;
    protected override double PluckPosition => 0.12;
    protected override (double Volume, double Under) Harmonics => (1.8, 0.3);

    private static readonly DrivenAmp Amp = new(tightHz: 110, middleDb: 5, first: 6, second: 2, scoopDb: 0, topHz: 4800, level: 0.19);

    public override void Process(Span<float> mix, AmpState state) => Amp.Process(mix, state);
}

/// <summary>High gain: tight lows, hollowed middle, everything clipped hard: power chords, chugs and screaming harmonics.</summary>
public sealed class DistortionElectric : Instrument
{
    public override string Name => CoreText.Instrument_Distortion;
    public override string Description => CoreText.InstrumentInfo_Distortion;
    public override double RingSeconds => 4;
    protected override double Sustain => 30;
    protected override double Dullness => 2.5;
    protected override double PluckHz => 3200;
    protected override double Scrape => 0.6;
    protected override double PluckPosition => 0.09;
    protected override (double Volume, double Under) Harmonics => (2, 0.35);

    private static readonly DrivenAmp Amp = new(tightHz: 170, middleDb: 4, first: 28, second: 5, scoopDb: -4, topHz: 5200, level: 0.13);

    public override void Process(Span<float> mix, AmpState state) => Amp.Process(mix, state);
}

/// <summary>Per-note changes to a pluck: softer (legato), darker and shorter (palm mute), louder (accent)…</summary>
/// <param name="StopsAt">Seconds after which the note will be damped anyway (not let ring): nothing later needs rendering.</param>
/// <param name="Muted">Palm-muted: dark and dying away within a fraction of a second.</param>
/// <param name="Harmonic">A harmonic: only every n-th overtone of the string sounds (2 = an octave up).</param>
/// <param name="Under">A harmonic: how much of the string's own note is left under it, against the instrument's usual.</param>
/// <param name="LetsThrough">A harmonic with the string's own note as loud as itself (semi-harmonic).</param>
/// <param name="Path">Slides: the pitch follows this way instead of the articulation.</param>
public sealed record PluckOptions(double Volume = 1, double Brightness = 1, double MaxFeedback = 1, double? PluckPosition = null,
    double? StopsAt = null, bool Muted = false, PitchPath? Path = null, int Harmonic = 0, double Under = 1, bool LetsThrough = false)
{
    public static PluckOptions Normal { get; } = new();
}

/// <summary>
/// A synthesiser instead of a string: two slightly detuned sawtooth waves through a low-pass filter
/// that opens on the attack and closes as the note sustains (the classic analogue "pluck-lead" sound).
/// It overrides <see cref="Instrument.Pluck"/> completely; bends and vibrato still work because the
/// oscillators follow the articulation's pitch curve.
/// </summary>
public sealed class SynthLead : Instrument
{
    public override string Name => CoreText.Instrument_Synth;
    public override string Description => CoreText.InstrumentInfo_Synth;
    public override double RingSeconds => 2.2;
    public override float Volume => 0.22f;

    public override float[] Pluck(double frequency, Random random, Articulation? articulation = null, double noteSeconds = 0,
        PluckOptions? options = null)
    {
        var o = options ?? PluckOptions.Normal;
        if (o is { Harmonic: > 1, LetsThrough: true })
        {
            var over = Pluck(frequency, random, articulation, noteSeconds, o with { LetsThrough = false });
            var own = Pluck(frequency, random, articulation, noteSeconds, o with { LetsThrough = false, Harmonic = 0 });
            return [.. over.Zip(own, (a, b) => a * 0.8f + b * 0.35f)];
        }
        if (o.Harmonic > 1) frequency *= o.Harmonic;
        var rate = WaveRenderer.SampleRate;
        var seconds = o.Muted ? MutedSeconds : Math.Max(RingSeconds, noteSeconds + 0.3);
        var total = (int)(rate * seconds);
        var output = new float[Heard(total, o)];

        // a muted note (palm mute / low feedback) gets a short, dark envelope
        var shortNote = o.MaxFeedback < 0.99;
        var decay = shortNote ? 0.12 : 0.9;           // seconds for the level to fall towards sustain
        var sustain = shortNote ? 0.0 : 0.55;
        var brightness = Math.Clamp(o.Brightness, 0.2, 1.0);

        double phase1 = random.NextDouble(), phase2 = random.NextDouble();
        double low1 = 0, low2 = 0;                    // two one-pole stages = a 12 dB filter
        var shiftAt = Movement(articulation, noteSeconds, o);
        double f = shiftAt is null ? frequency : frequency * Math.Pow(2, shiftAt(0) / 12), step = 0;
        var k = 0.0;
        // the envelope and the filter's sweep fall by the same factor every sample: no exponent to work out each time
        double fall = 1, fallStep = Math.Exp(-1 / (decay * rate)), sweep = 1, sweepStep = Math.Exp(-1 / (0.35 * rate));
        for (var n = 0; n < output.Length; n++, fall *= fallStep, sweep *= sweepStep, f += step)
        {
            var t = n / (double)rate;
            if (shiftAt is not null && n % MovementStep == 0)
                step = (frequency * Math.Pow(2, shiftAt((n + MovementStep) / (double)rate) / 12) - f) / MovementStep;

            phase1 += f * 1.003 / rate; phase1 -= Math.Floor(phase1);
            phase2 += f * 0.997 / rate; phase2 -= Math.Floor(phase2);
            var saw = (2 * phase1 - 1) + (2 * phase2 - 1);

            var attack = Math.Min(1, t / 0.006);
            var level = attack * (sustain + (1 - sustain) * fall);
            if (n % 16 == 0) // the filter moves slowly: adjusted 2 700 times a second
            {
                var cutoff = 300 + 5200 * brightness * sweep + 900 * brightness;
                k = 1 - Math.Exp(-2 * Math.PI * Math.Min(cutoff, rate * 0.45) / rate);
            }
            low1 += k * (saw - low1);
            low2 += k * (low1 - low2);

            var fade = n < total - rate / 10 ? 1.0 : (total - n) / (rate / 10.0);
            output[n] = (float)(low2 * level * fade * Volume * o.Volume);
        }
        return output;
    }

    public override void Process(Span<float> mix, AmpState state)
    {
        for (var i = 0; i < mix.Length; i++) mix[i] = MathF.Tanh(mix[i] * 1.3f) / 1.3f; // gentle warmth
    }
}

/// <summary>
/// A wide synth for the melody of a written song, where a voice would sing: seven saws detuned around the note
/// (a "supersaw") plus one an octave down, a soft attack, a slow vibrato that comes in as the note is held, and a
/// gentle filter. Not offered as a tone of its own.
/// </summary>
public sealed class WideSynth : Instrument
{
    public override string Name => Loc.Get("Instrument_WideSynth");
    public override string Description => Loc.Get("InstrumentInfo_WideSynth");
    public override double RingSeconds => 1.2;
    public override float Volume => 0.2f;

    private static readonly double[] Detune = [-0.019, -0.011, -0.004, 0, 0.004, 0.011, 0.019]; // in octaves: about ±23 cents

    public override float[] Pluck(double frequency, Random random, Articulation? articulation = null, double noteSeconds = 0,
        PluckOptions? options = null)
    {
        var o = options ?? PluckOptions.Normal;
        var rate = WaveRenderer.SampleRate;
        var total = (int)(rate * Math.Max(RingSeconds, noteSeconds + 0.35));
        var output = new float[Heard(total, o)];
        var ratios = Detune.Select(d => Math.Pow(2, d)).ToArray();
        var phases = ratios.Select(_ => random.NextDouble()).ToArray();
        var sub = random.NextDouble();
        double low1 = 0, low2 = 0;
        var cutoff = 900 + 2600 * Math.Clamp(o.Brightness, 0.2, 1.0);
        var k = 1 - Math.Exp(-2 * Math.PI * Math.Min(cutoff, rate * 0.45) / rate);
        var vibratoPhase = random.NextDouble();
        for (var n = 0; n < output.Length; n++)
        {
            var t = n / (double)rate;
            // vibrato: 5 Hz, about ±12 cents, fading in after a quarter of a second
            var depth = Math.Clamp((t - 0.25) / 0.4, 0, 1) * 0.007;
            var f = frequency * (1 + depth * Math.Sin(2 * Math.PI * (5 * t + vibratoPhase)));
            var saw = 0.0;
            for (var v = 0; v < ratios.Length; v++)
            {
                phases[v] += f * ratios[v] / rate; phases[v] -= Math.Floor(phases[v]);
                saw += 2 * phases[v] - 1;
            }
            sub += f * 0.5 / rate; sub -= Math.Floor(sub);
            var x = saw / 3.2 + (2 * sub - 1) * 0.35;
            low1 += k * (x - low1);
            low2 += k * (low1 - low2);
            var attack = Math.Min(1, t / 0.045);
            var swell = 0.85 + 0.15 * Math.Min(1, t / 0.3);
            var fade = n < total - rate / 6 ? 1.0 : (total - n) / (rate / 6.0);
            output[n] = (float)(low2 * attack * swell * fade * Volume * o.Volume);
        }
        return output;
    }

    public override void Process(Span<float> mix, AmpState state)
    {
        for (var i = 0; i < mix.Length; i++) mix[i] = MathF.Tanh(mix[i] * 1.2f) / 1.2f;
    }
}

/// <summary>
/// Electric bass for the backing band: a darker, longer-sustaining string with the fundamental kept strong
/// (plucked further from the bridge), through a gentle amp. Not offered as a tone of its own.
/// </summary>
public sealed class BassGuitar : Instrument
{
    public override string Name => CoreText.Instrument_Bass;
    public override string Description => CoreText.InstrumentInfo_Bass;
    public override double RingSeconds => 3;
    protected override double Sustain => 20;
    protected override double Dullness => 7;
    protected override double PluckHz => 1100;
    protected override double PluckPosition => 0.25;
    public override float Volume => 0.5f;

    public override void Process(Span<float> mix, AmpState state)
    {
        for (var i = 0; i < mix.Length; i++) mix[i] = MathF.Tanh(mix[i] * 1.4f) / 1.4f;
        LowPass(mix, 2500, ref state.Filters[0]);
    }
}

/// <summary>
/// A synthesised drum kit for the backing band. The "frequency" a note asks for is turned back into its
/// General MIDI drum number (36 kick, 38 snare, 42 closed hi-hat, 49 crash…), and that drum is synthesised:
/// a pitch-dropping sine for kick and toms, a tone plus noise for the snare, filtered noise for cymbals.
/// </summary>
public sealed class DrumKit : Instrument
{
    public override string Name => CoreText.Instrument_Drums;
    public override string Description => CoreText.InstrumentInfo_Drums;
    public override float Volume => 0.5f;

    public override float[] Pluck(double frequency, Random random, Articulation? articulation = null, double noteSeconds = 0,
        PluckOptions? options = null)
    {
        var drum = (int)Math.Round(69 + 12 * Math.Log2(frequency / 440.0));
        var volume = Volume * (float)(options?.Volume ?? 1);
        return drum switch
        {
            35 or 36 => Drop(random, 120, 45, 0.35, volume * 1.3f, click: 0.4),                  // kick
            37 => Noise(random, 0.05, 2500, 8000, volume * 0.5f),                                     // side stick
            38 or 40 => Snare(random, volume),                                                       // snare
            39 => Noise(random, 0.15, 1200, 6000, volume * 0.8f),                                    // clap
            41 or 43 or 45 or 47 or 48 or 50 => Drop(random, TomPitch(drum) * 1.4, TomPitch(drum), 0.45, volume),
            42 or 44 or 92 => Noise(random, drum == 44 ? 0.04 : 0.06, 7000, 0, volume * 0.45f),  // closed / pedal hi-hat
            46 or 93 => Noise(random, 0.35, 7000, 0, volume * 0.4f),                                  // open hi-hat
            49 or 52 or 55 or 57 => Noise(random, 1.6, 4500, 0, volume * 0.5f),                      // crash, china, splash
            51 or 53 or 59 => Ride(random, volume * 0.35f),                                          // ride
            _ => Noise(random, 0.1, 3000, 0, volume * 0.4f),                                          // anything else: a short tick
        };
    }

    private static double TomPitch(int drum) => drum switch { 41 => 80, 43 => 95, 45 => 110, 47 => 130, 48 => 150, _ => 175 };

    /// <summary>A sine whose pitch falls quickly (kick, toms), with an optional click on the attack.</summary>
    private static float[] Drop(Random random, double from, double to, double seconds, float volume, double click = 0)
    {
        var rate = WaveRenderer.SampleRate;
        var output = new float[(int)(rate * seconds)];
        var phase = 0.0;
        double drop = 1, dropStep = Math.Exp(-1 / (0.04 * rate)), level = 1, levelStep = Fall(seconds / 4);
        for (var n = 0; n < output.Length; n++, drop *= dropStep, level *= levelStep)
        {
            var t = n / (double)rate;
            var f = to + (from - to) * drop;
            phase += 2 * Math.PI * f / rate;
            var tick = t < 0.004 ? click * (random.NextDouble() * 2 - 1) : 0;
            output[n] = (float)((Math.Sin(phase) * level + tick) * volume);
        }
        return output;
    }

    /// <summary>The factor per sample of a sound that dies away to 1/e in <paramref name="seconds"/>.</summary>
    private static double Fall(double seconds) => Math.Exp(-1 / (seconds * WaveRenderer.SampleRate));

    /// <summary>Noise through a high-pass (and optional low-pass), fading out over its length.</summary>
    private static float[] Noise(Random random, double seconds, double highPass, double lowPass, float volume)
    {
        var rate = WaveRenderer.SampleRate;
        var output = new float[(int)(rate * seconds)];
        var hp = (float)Math.Exp(-2 * Math.PI * highPass / rate);
        var lp = lowPass > 0 ? (float)(1 - Math.Exp(-2 * Math.PI * lowPass / rate)) : 1f;
        float last = 0, high = 0, low = 0;
        double level = 1, levelStep = Fall(seconds / 4);
        for (var n = 0; n < output.Length; n++, level *= levelStep)
        {
            var x = (float)(random.NextDouble() * 2 - 1);
            high = hp * (high + x - last); // one-pole high-pass
            last = x;
            low += lp * (high - low);
            output[n] = low * (float)level * volume;
        }
        return output;
    }

    private static float[] Snare(Random random, float volume)
    {
        var body = Drop(random, 260, 185, 0.2, volume * 0.6f);
        var wires = Noise(random, 0.22, 1500, 9000, volume * 0.9f);
        for (var i = 0; i < body.Length; i++) wires[i] += body[i];
        return wires;
    }

    /// <summary>A ride: a bell-like ping of a few inharmonic partials over a quiet wash of noise.</summary>
    private static float[] Ride(Random random, float volume)
    {
        var rate = WaveRenderer.SampleRate;
        var output = Noise(random, 1.2, 6000, 0, volume * 0.6f);
        double[] partials = [520, 1240, 2010, 3150];
        var fall = Fall(0.3);
        foreach (var f in partials)
        {
            // a dying sine, each sample from the two before it: sin(n+1) = 2·cos(w)·sin(n) − sin(n−1)
            var w = 2 * Math.PI * f / rate;
            double turn = 2 * Math.Cos(w) * fall, damp = fall * fall, before = -Math.Sin(w) / fall, now = 0;
            for (var n = 0; n < output.Length; n++)
            {
                output[n] += (float)(now * volume / partials.Length);
                (before, now) = (now, turn * now - damp * before);
            }
        }
        return output;
    }
}
