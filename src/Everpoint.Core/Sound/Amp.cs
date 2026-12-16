using Everpoint.Core.Services;

namespace Everpoint.Core.Sound;

/// <summary>A two-pole filter (the well-known "cookbook" shapes): what wood, a speaker and an amp's tone circuit do to a sound.</summary>
public readonly struct Biquad
{
    private readonly float _b0, _b1, _b2, _a1, _a2;

    private Biquad(double b0, double b1, double b2, double a0, double a1, double a2) =>
        (_b0, _b1, _b2, _a1, _a2) = ((float)(b0 / a0), (float)(b1 / a0), (float)(b2 / a0), (float)(a1 / a0), (float)(a2 / a0));

    public static Biquad LowPass(double hz, double q = 0.707)
    {
        var (cos, alpha) = At(hz, q);
        return new Biquad((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
    }

    public static Biquad HighPass(double hz, double q = 0.707)
    {
        var (cos, alpha) = At(hz, q);
        return new Biquad((1 + cos) / 2, -1 - cos, (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
    }

    /// <summary>Louder (or with a negative gain quieter) around one frequency.</summary>
    public static Biquad Peak(double hz, double q, double decibels)
    {
        var (cos, alpha) = At(hz, q);
        var a = Math.Pow(10, decibels / 40);
        return new Biquad(1 + alpha * a, -2 * cos, 1 - alpha * a, 1 + alpha / a, -2 * cos, 1 - alpha / a);
    }

    private static (double Cos, double Alpha) At(double hz, double q)
    {
        var w = 2 * Math.PI * hz / WaveRenderer.SampleRate;
        return (Math.Cos(w), Math.Sin(w) / (2 * q));
    }

    /// <summary>Filters a piece; <paramref name="z1"/> and <paramref name="z2"/> are what it remembers from the piece before.</summary>
    public void Process(Span<float> mix, ref float z1, ref float z2)
    {
        float s1 = z1, s2 = z2;
        for (var i = 0; i < mix.Length; i++)
        {
            var x = mix[i];
            var y = _b0 * x + s1;
            s1 = _b1 * x - _a1 * y + s2;
            s2 = _b2 * x - _a2 * y;
            mix[i] = y;
        }
        // a sound that has died away: numbers too small to hear make some processors very slow
        (z1, z2) = (MathF.Abs(s1) < 1e-15f ? 0 : s1, MathF.Abs(s2) < 1e-15f ? 0 : s2);
    }
}

/// <summary>What an amp remembers between two pieces of sound.</summary>
public sealed class AmpState
{
    public float[] Filters { get; } = new float[32];

    /// <summary>One filter after another.</summary>
    internal void Run(Span<float> mix, Biquad[] chain, int from = 0)
    {
        for (var i = 0; i < chain.Length; i++) chain[i].Process(mix, ref Filters[from + 2 * i], ref Filters[from + 2 * i + 1]);
    }
}

/// <summary>
/// A driven guitar amp: the tone shaped before the valves (tight lows, pushed middle), two stages that clip softly and
/// unevenly one after the other, and a closed speaker cabinet, which takes the fizz away and adds its own voice.
/// </summary>
/// <param name="first">How hard the first stage is driven.</param>
/// <param name="second">How hard the second one is.</param>
internal sealed class DrivenAmp(double tightHz, double middleDb, double first, double second, double scoopDb, double topHz, double level)
{
    private readonly Biquad[] _before = [Biquad.HighPass(tightHz), Biquad.Peak(850, 0.6, middleDb)];
    private readonly Biquad[] _cabinet =
        [Biquad.HighPass(75, 0.9), Biquad.Peak(120, 1, 3), Biquad.Peak(550, 0.8, scoopDb), Biquad.Peak(2600, 1.1, 5), Biquad.LowPass(topHz, 0.8), Biquad.LowPass(topHz * 1.15, 0.6)];

    private readonly float _first = (float)first, _second = (float)second, _level = (float)level;
    private readonly float _between = (float)(1 - Math.Exp(-2 * Math.PI * 7000 / (2 * WaveRenderer.SampleRate)));

    public void Process(Span<float> mix, AmpState state)
    {
        state.Run(mix, _before);
        const int own = 16; // after the filters' places
        float last = state.Filters[own], low = state.Filters[own + 1], rest = state.Filters[own + 2];
        for (var i = 0; i < mix.Length; i++)
        {
            // twice as many samples where it clips: the new overtones above hearing don't fold back as harsh ones
            var x = mix[i];
            var sum = 0f;
            for (var half = 0; half < 2; half++)
            {
                var v = Clip((half == 0 ? (last + x) * 0.5f : x) * _first + 0.25f) - Offset;
                low += _between * (v - low);
                rest += 0.0007f * (low - rest); // between the stages nothing steady gets through
                sum += Clip((low - rest) * _second);
            }
            last = x;
            mix[i] = sum * 0.5f * _level;
        }
        (state.Filters[own], state.Filters[own + 1], state.Filters[own + 2]) = (last, low, rest);
        state.Run(mix, _cabinet, 4);
    }

    private static readonly float Offset = Clip(0.25f);

    /// <summary>Very close to tanh, and much quicker.</summary>
    private static float Clip(float x)
    {
        x = Math.Clamp(x, -3f, 3f);
        return x * (27 + x * x) / (27 + 9 * x * x);
    }
}
