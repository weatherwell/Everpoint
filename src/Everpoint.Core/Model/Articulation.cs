using System.Text.Json.Serialization;

namespace Everpoint.Core.Model;

/// <summary>
/// How a note is played: bent up (by ½, a full tone or 1½ tones), optionally released back down,
/// and/or with vibrato. Describes the pitch over time; the synth and the fretboard animation both use it.
/// </summary>
/// <param name="BendSemitones">0 = no bend, 1 = "½" bend, 2 = "full", 3 = "1½".</param>
/// <param name="Release">Bend up, hold, then let the string back down.</param>
/// <param name="Vibrato">
/// Guitar vibrato: quick little bends from the note up by about a semitone's half and back, three times,
/// then the string rests at the note again. It only goes one way — the pitch never drops below the note.
/// On a bent note it works the other way: the bend is eased off a little and pushed back up.
/// </param>
public sealed record Articulation(int BendSemitones = 0, bool Release = false, bool Vibrato = false,
    IReadOnlyList<BendPoint>? Curve = null)
{
    public const double BendStart = 0.04, BendTime = 0.16;
    public const double VibratoStart = 0.1, VibratoRate = 4.5, VibratoDepth = 0.5;
    public const int VibratoCycles = 3;

    [JsonIgnore]
    public bool IsNone => BendSemitones == 0 && !Vibrato && Curve is not { Count: > 0 };

    /// <summary>Highest pitch the bend reaches, in semitones.</summary>
    [JsonIgnore]
    public double MaxBend => Curve is { Count: > 0 } c ? c.Max(p => p.Semitones) : BendSemitones;

    /// <summary>0 → 1 while the string is pushed, back to 0 on release.</summary>
    public double BendProgress(double t, double noteSeconds)
    {
        if (BendSemitones == 0) return 0;
        var up = Smooth((t - BendStart) / BendTime);
        if (!Release) return up;
        var releaseAt = Math.Max(BendStart + BendTime + 0.08, noteSeconds * 0.6);
        return up * (1 - Smooth((t - releaseAt) / BendTime));
    }

    /// <summary>
    /// 0…1 vibrato pushes: 0 → 1 → 0, up to three times (fewer if the note is too short), then 0.
    /// On a bent note it starts once the bend has arrived.
    /// </summary>
    public double VibratoWave(double t, double noteSeconds)
    {
        if (!Vibrato) return 0;
        var start = BendSemitones > 0 ? BendStart + BendTime : VibratoStart;
        var cycles = Math.Clamp((int)Math.Floor((noteSeconds - start) * VibratoRate), 1, VibratoCycles);
        var phase = (t - start) * VibratoRate; // in cycles
        if (phase <= 0 || phase >= cycles) return 0;
        return (1 - Math.Cos(2 * Math.PI * phase)) / 2;
    }

    /// <summary>Pitch change in semitones at time t (seconds after the pluck).</summary>
    public double ShiftAt(double t, double noteSeconds)
    {
        var bend = Curve is { Count: > 0 } curve ? CurveAt(curve, t / Math.Max(noteSeconds, 0.05)) : BendSemitones * BendProgress(t, noteSeconds);
        var vibrato = VibratoDepth * VibratoWave(t, noteSeconds);
        return MaxBend > 0 ? bend - vibrato : bend + vibrato; // on a bend: ease off and back up
    }

    /// <summary>Linear interpolation along the curve (positions are fractions of the note).</summary>
    private static double CurveAt(IReadOnlyList<BendPoint> curve, double position)
    {
        if (position <= curve[0].Position) return curve[0].Semitones;
        for (var i = 1; i < curve.Count; i++)
            if (position <= curve[i].Position)
            {
                var (a, b) = (curve[i - 1], curve[i]);
                var span = Math.Max(1e-6, b.Position - a.Position);
                return a.Semitones + (b.Semitones - a.Semitones) * (position - a.Position) / span;
            }
        return curve[^1].Semitones;
    }

    /// <summary>Short mark for the tab strip: "↑½", "↑full ↓", "~".</summary>
    [JsonIgnore]
    public string Mark
    {
        get
        {
            var bend = BendSemitones switch { 1 => "↑½", 2 => "↑full", 3 => "↑1½", _ => "" };
            if (Release && bend != "") bend += "↓";
            if (Curve is { Count: > 0 } c)
            {
                var top = c.Max(p => p.Semitones);
                var amount = top switch { <= 0.75 => "¼", <= 1.25 => "½", <= 2.5 => "full", _ => "1½" };
                bend = (c[0].Semitones > 0.25 ? "pb " : "↑") + amount + (c[^1].Semitones < top - 0.25 ? "↓" : "");
            }
            return (bend + (Vibrato ? " ~" : "")).Trim();
        }
    }

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }
}

/// <summary>A point of a bend curve: when (fraction of the note, 0…1) and how high (semitones).</summary>
public sealed record BendPoint(double Position, double Semitones);
