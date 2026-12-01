using System.Text.Json.Serialization;

namespace Everpoint.Core.Model;

/// <summary>
/// How a note is played: bent up (by ½, a full tone or 1½ tones), optionally released back down,
/// and/or with vibrato. Describes the pitch over time; the synth and the fretboard animation both use it.
/// </summary>
/// <param name="BendSemitones">0 = no bend, 1 = "½" bend, 2 = "full", 3 = "1½".</param>
/// <param name="Release">Bend up, hold, then let the string back down.</param>
/// <param name="Vibrato">A gentle wobble of the pitch (about ±¼ semitone, 5.5 times a second).</param>
public sealed record Articulation(int BendSemitones = 0, bool Release = false, bool Vibrato = false)
{
    public const double BendStart = 0.04, BendTime = 0.16, VibratoRate = 5.5, VibratoDepth = 0.28;

    [JsonIgnore]
    public bool IsNone => BendSemitones == 0 && !Vibrato;

    /// <summary>0 → 1 while the string is pushed, back to 0 on release.</summary>
    public double BendProgress(double t, double noteSeconds)
    {
        if (BendSemitones == 0) return 0;
        var up = Smooth((t - BendStart) / BendTime);
        if (!Release) return up;
        var releaseAt = Math.Max(BendStart + BendTime + 0.08, noteSeconds * 0.6);
        return up * (1 - Smooth((t - releaseAt) / BendTime));
    }

    /// <summary>−1…1 wobble, fading in after the attack.</summary>
    public double VibratoWave(double t)
    {
        if (!Vibrato) return 0;
        var fadeIn = Smooth((t - 0.12) / 0.25);
        return Math.Sin(2 * Math.PI * VibratoRate * t) * fadeIn;
    }

    /// <summary>Pitch change in semitones at time t (seconds after the pluck).</summary>
    public double ShiftAt(double t, double noteSeconds) =>
        BendSemitones * BendProgress(t, noteSeconds) + VibratoDepth * VibratoWave(t);

    /// <summary>Short mark for the tab strip: "↑½", "↑full ↓", "~".</summary>
    [JsonIgnore]
    public string Mark
    {
        get
        {
            var bend = BendSemitones switch { 1 => "↑½", 2 => "↑full", 3 => "↑1½", _ => "" };
            if (Release && bend != "") bend += "↓";
            return (bend + (Vibrato ? " ~" : "")).Trim();
        }
    }

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }
}
