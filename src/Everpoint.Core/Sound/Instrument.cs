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

    /// <summary>How long a note rings, in seconds.</summary>
    public virtual double RingSeconds => 1.6;

    /// <summary>Energy kept on every pass through the string (closer to 1 = longer sustain).</summary>
    protected virtual double Feedback => 0.996;

    /// <summary>0…1: how bright the pluck is (a soft finger is dark, a pick is bright).</summary>
    protected virtual double Brightness => 1.0;

    /// <summary>Where the string is plucked, as a fraction of its length from the bridge (0.5 = middle, soft).</summary>
    protected virtual double PluckPosition => 0.18;

    public virtual float Volume => 0.35f;

    /// <summary>The sound of one plucked note at a frequency; with an articulation its pitch moves (bend, vibrato).</summary>
    public virtual float[] Pluck(double frequency, Random random, Articulation? articulation = null, double noteSeconds = 0,
        PluckOptions? options = null)
    {
        var o = options ?? PluckOptions.Normal;
        var rate = WaveRenderer.SampleRate;
        var period = Math.Max(2, (int)Math.Round(rate / frequency));
        var brightness = Math.Clamp(Brightness * o.Brightness, 0.02, 1);
        var pluckPosition = o.PluckPosition ?? PluckPosition;
        var volume = Volume * (float)o.Volume;
        var feedbackValue = Math.Min(Feedback, o.MaxFeedback);

        // excitation: noise, low-passed for a softer attack…
        var excitation = new float[period];
        var smooth = 0.0;
        for (var i = 0; i < period; i++)
        {
            smooth += brightness * (random.NextDouble() * 2 - 1 - smooth);
            excitation[i] = (float)smooth;
        }
        // …with the notch a pick position makes (plucking at 1/n of the string cancels every n-th harmonic)
        var shift = Math.Clamp((int)(period * pluckPosition), 1, period - 1);
        var buffer = new float[period];
        for (var i = 0; i < period; i++) buffer[i] = excitation[i] - 0.9f * excitation[(i + shift) % period];

        if (Movement(articulation, noteSeconds, o) is { } shiftAt)
        {
            var moving = PluckMoving(frequency, buffer, shiftAt, Math.Max(noteSeconds, 0.3), (float)feedbackValue, volume,
                Heard(int.MaxValue, o));
            return o.Muted ? Mute(moving, frequency) : moving;
        }

        // a long note (a whole note, or one tied over the bar line) keeps sounding for as long as it is held,
        // dying away naturally, instead of being cut off after the usual ring time
        var held = Math.Min(o.StopsAt ?? noteSeconds, 16);
        var total = (int)(rate * (o.Muted ? Math.Min(RingSeconds, MutedSeconds) : Math.Max(RingSeconds, held + 0.15)));
        var output = new float[Heard(total, o)];
        var half = (float)feedbackValue * 0.5f;
        var fadeFrom = total - rate / 10; // fade the very end so the tail stops cleanly
        var at = 0;
        for (var n = 0; n < output.Length; n++)
        {
            var next = at + 1 < period ? at + 1 : 0;
            var sample = buffer[at];
            buffer[at] = half * (sample + buffer[next]);
            at = next;
            output[n] = n < fadeFrom ? sample * volume : sample * volume * ((float)(total - n) / (total - fadeFrom));
        }
        return o.Muted ? Mute(output, frequency) : output;
    }

    /// <summary>
    /// How much of a note <paramref name="total"/> samples long has to be made: one that will be damped anyway
    /// (a sixteenth in a fast run) only up to there, not its whole ring.
    /// </summary>
    protected static int Heard(int total, PluckOptions options)
    {
        if (options.StopsAt is not { } stops) return total;
        const double margin = 0.03; // the damping itself takes 12 ms, and no note is shorter than that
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
        var cutoff = Math.Max(500, frequency * 2.2);
        var k = (float)(1 - Math.Exp(-2 * Math.PI * cutoff / rate));
        float low1 = 0, low2 = 0;
        var muted = new float[length];
        for (var n = 0; n < length; n++)
        {
            low1 += k * (output[n] - low1);
            low2 += k * (low1 - low2);
            var t = n / (double)rate;
            var envelope = Math.Exp(-t / 0.085) * (n > length - rate / 50 ? (length - n) / (rate / 50.0) : 1);
            muted[n] = (float)(low2 * envelope * 3.5); // the filter takes the bright attack out: a chug is still played hard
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
    /// Karplus–Strong with a delay that changes length while the string rings: a shorter loop is a higher note,
    /// exactly what pushing a string sideways does. Fractional lengths are read by linear interpolation.
    /// </summary>
    private float[] PluckMoving(double frequency, float[] excitation, Func<double, double> shiftAt, double noteSeconds,
        float feedback, float volume, int heard)
    {
        var rate = WaveRenderer.SampleRate;
        var start = excitation.Length;
        var total = Math.Max((int)(rate * RingSeconds), (int)(rate * (noteSeconds + 0.3)));
        var made = Math.Min(total, heard);
        var y = new float[made];
        Array.Copy(excitation, y, Math.Min(start, made));
        var g = feedback;

        float Read(double position)
        {
            if (position < 0) return 0;
            var i = (int)position;
            var frac = (float)(position - i);
            return i + 1 < made ? y[i] + frac * (y[i + 1] - y[i]) : y[i];
        }

        double DelayAt(int n) => rate / (frequency * Math.Pow(2, shiftAt(n / (double)rate) / 12));

        double delay = DelayAt(start), step = 0;
        for (var n = start; n < made; n++, delay += step)
        {
            if ((n - start) % MovementStep == 0) step = (DelayAt(n + MovementStep) - delay) / MovementStep;
            var p = n - delay;
            y[n] = g * 0.5f * (Read(p) + Read(p - 1));
        }

        var fadeFrom = total - rate / 10;
        for (var n = 0; n < made; n++)
        {
            var fade = n < fadeFrom ? 1f : (float)(total - n) / (total - fadeFrom);
            y[n] *= volume * fade;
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
        [new SteelAcoustic(), new NylonGuitar(), new CleanElectric(), new OverdriveElectric(), new SynthLead()];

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

/// <summary>Steel-string acoustic: bright pick attack, medium sustain (the original Everpoint sound).</summary>
public sealed class SteelAcoustic : Instrument
{
    public override string Name => CoreText.Instrument_Acoustic;
    public override string Description => CoreText.InstrumentInfo_Acoustic;
}

/// <summary>Classical guitar: nylon strings plucked with fingers — darker, rounder, shorter.</summary>
public sealed class NylonGuitar : Instrument
{
    public override string Name => CoreText.Instrument_Nylon;
    public override string Description => CoreText.InstrumentInfo_Nylon;
    public override double RingSeconds => 1.3;
    protected override double Feedback => 0.993;
    protected override double Brightness => 0.35;
    protected override double PluckPosition => 0.33;
}

/// <summary>Electric guitar through a clean amp: long sustain, smooth top, a touch of warmth.</summary>
public sealed class CleanElectric : Instrument
{
    public override string Name => CoreText.Instrument_Clean;
    public override string Description => CoreText.InstrumentInfo_Clean;
    public override double RingSeconds => 2.4;
    protected override double Feedback => 0.9985;
    protected override double Brightness => 0.6;
    protected override double PluckPosition => 0.12;

    public override void Process(Span<float> mix, AmpState state)
    {
        for (var i = 0; i < mix.Length; i++) mix[i] = MathF.Tanh(mix[i] * 1.5f) / 1.5f; // valve warmth
        LowPass(mix, 6000, ref state.Filters[0]);
    }
}

/// <summary>Electric guitar through a driven amp: compressed, sustaining, harmonically rich.</summary>
public sealed class OverdriveElectric : Instrument
{
    public override string Name => CoreText.Instrument_Overdrive;
    public override string Description => CoreText.InstrumentInfo_Overdrive;
    public override double RingSeconds => 2.6;
    protected override double Feedback => 0.9992;
    protected override double Brightness => 0.75;
    protected override double PluckPosition => 0.1;

    public override void Process(Span<float> mix, AmpState state)
    {
        LowPass(mix, 3500, ref state.Filters[0]);                            // tame pick noise before the drive
        for (var i = 0; i < mix.Length; i++) mix[i] = MathF.Tanh(mix[i] * 9f); // soft clipping = distortion
        LowPass(mix, 4200, ref state.Filters[1]);                            // speaker cabinet
        for (var i = 0; i < mix.Length; i++) mix[i] *= 0.55f;
    }
}

/// <summary>What an amp remembers between two pieces of sound: the last output of each of its filters.</summary>
public sealed class AmpState
{
    public float[] Filters { get; } = new float[4];
}

/// <summary>Per-note changes to a pluck: softer (legato), darker and shorter (palm mute), louder (accent)…</summary>
/// <param name="StopsAt">Seconds after which the note will be damped anyway (not let ring): nothing later needs rendering.</param>
/// <param name="Muted">Palm-muted: dark and dying away within a fraction of a second.</param>
/// <param name="Path">Slides: the pitch follows this way instead of the articulation.</param>
public sealed record PluckOptions(double Volume = 1, double Brightness = 1, double MaxFeedback = 1, double? PluckPosition = null,
    double? StopsAt = null, bool Muted = false, PitchPath? Path = null)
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
/// Electric bass for the backing band: a darker, longer-sustaining string with the fundamental kept strong
/// (plucked further from the bridge), through a gentle amp. Not offered as a tone of its own.
/// </summary>
public sealed class BassGuitar : Instrument
{
    public override string Name => CoreText.Instrument_Bass;
    public override string Description => CoreText.InstrumentInfo_Bass;
    public override double RingSeconds => 2.2;
    protected override double Feedback => 0.9985;
    protected override double Brightness => 0.35;
    protected override double PluckPosition => 0.3;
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
