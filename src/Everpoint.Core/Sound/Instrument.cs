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

        if (articulation is { IsNone: false })
            return PluckMoving(frequency, buffer, articulation, Math.Max(noteSeconds, 0.3), (float)feedbackValue, volume);

        var total = (int)(rate * RingSeconds);
        var output = new float[total];
        var feedback = (float)feedbackValue;
        var fadeFrom = total - rate / 10; // fade the very end so the tail stops cleanly
        for (var n = 0; n < total; n++)
        {
            var i = n % period;
            var sample = buffer[i];
            buffer[i] = feedback * 0.5f * (sample + buffer[(i + 1) % period]);
            var fade = n < fadeFrom ? 1f : (float)(total - n) / (total - fadeFrom);
            output[n] = sample * volume * fade;
        }
        return output;
    }

    /// <summary>
    /// A note on a known string (0 = low E … 5 = high E; −1 = unknown). Synthesised tones sound the same on every
    /// string; a sampled guitar uses the recording of that very string.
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
    private float[] PluckMoving(double frequency, float[] excitation, Articulation articulation, double noteSeconds,
        float feedback, float volume)
    {
        var rate = WaveRenderer.SampleRate;
        var start = excitation.Length;
        var total = Math.Max((int)(rate * RingSeconds), (int)(rate * (noteSeconds + 0.3)));
        var y = new float[total];
        Array.Copy(excitation, y, Math.Min(start, total));
        var g = feedback;

        float Read(double position)
        {
            if (position < 0) return 0;
            var i = (int)position;
            var frac = (float)(position - i);
            return i + 1 < total ? y[i] + frac * (y[i + 1] - y[i]) : y[i];
        }

        for (var n = start; n < total; n++)
        {
            var t = n / (double)rate;
            var delay = rate / (frequency * Math.Pow(2, articulation.ShiftAt(t, noteSeconds) / 12));
            var p = n - delay;
            y[n] = g * 0.5f * (Read(p) + Read(p - 1));
        }

        var fadeFrom = total - rate / 10;
        for (var n = 0; n < total; n++)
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

    /// <summary>The tones offered in the app: the synthesised ones, then real recorded guitars if they are installed.</summary>
    public static IReadOnlyList<Instrument> Available => _available ??= [.. All, .. SampledInstrument.Installed()];
    private static IReadOnlyList<Instrument>? _available;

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
public sealed record PluckOptions(double Volume = 1, double Brightness = 1, double MaxFeedback = 1, double? PluckPosition = null,
    double? StopsAt = null)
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
        var seconds = Math.Max(RingSeconds, noteSeconds + 0.3);
        var total = (int)(rate * seconds);
        var output = new float[total];

        // a muted note (palm mute / low feedback) gets a short, dark envelope
        var shortNote = o.MaxFeedback < 0.99;
        var decay = shortNote ? 0.12 : 0.9;           // seconds for the level to fall towards sustain
        var sustain = shortNote ? 0.0 : 0.55;
        var brightness = Math.Clamp(o.Brightness, 0.2, 1.0);

        double phase1 = random.NextDouble(), phase2 = random.NextDouble();
        double low1 = 0, low2 = 0;                    // two one-pole stages = a 12 dB filter
        var noteLength = Math.Max(noteSeconds, 0.3);
        for (var n = 0; n < total; n++)
        {
            var t = n / (double)rate;
            var shift = articulation is { IsNone: false } a ? a.ShiftAt(t, noteLength) : 0;
            var f = frequency * Math.Pow(2, shift / 12);

            phase1 += f * 1.003 / rate; phase1 -= Math.Floor(phase1);
            phase2 += f * 0.997 / rate; phase2 -= Math.Floor(phase2);
            var saw = (2 * phase1 - 1) + (2 * phase2 - 1);

            var attack = Math.Min(1, t / 0.006);
            var level = attack * (sustain + (1 - sustain) * Math.Exp(-t / decay));
            var cutoff = 300 + 5200 * brightness * Math.Exp(-t / 0.35) + 900 * brightness; // filter sweep
            var k = 1 - Math.Exp(-2 * Math.PI * Math.Min(cutoff, rate * 0.45) / rate);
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
