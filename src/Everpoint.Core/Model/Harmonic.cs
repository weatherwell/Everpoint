namespace Everpoint.Core.Model;

/// <summary>How a harmonic is brought out of the string.</summary>
public enum HarmonicKind
{
    None,

    /// <summary>The open string touched lightly right over a fret: a pure, long bell.</summary>
    Natural,

    /// <summary>A fretted note touched further up with the picking hand's finger and plucked behind it: a soft bell.</summary>
    Artificial,

    /// <summary>The thumb brushes the string right after the pick: the fretted note is choked, only the squeal is left.</summary>
    Pinch,

    /// <summary>A pinch that lets the fretted note through: both are heard.</summary>
    Semi,

    /// <summary>The fretted note's string tapped over a fret further up, no pick.</summary>
    Tap,

    /// <summary>A held note tips over into the amp's feedback (only read from files).</summary>
    Feedback,
}

/// <summary>Where harmonics lie on a string and how high they sound.</summary>
public static class Harmonics
{
    /// <summary>Touch points as tabs write them (in frets), how far above the open string they sound, and which overtone it is.</summary>
    private static readonly (double Touch, int Above, int Overtone)[] Points =
    [
        (12, 12, 2), (7, 19, 3), (5, 24, 4), (4, 28, 5), (3.2, 31, 6), (2.7, 34, 7), (2.4, 36, 8), // from the nut to the middle
        (19, 19, 3), (24, 24, 4), (9, 28, 5), (16, 28, 5),                                         // the same ones again elsewhere
    ];

    /// <summary>How much higher than the fretted note a harmonic made with the picking hand can sound.</summary>
    public static IReadOnlyList<int> Heights { get; } = [12, 19, 24, 28];

    /// <summary>The height a kind is mostly played at: pinched ones squeal two octaves up.</summary>
    public static int UsualHeight(HarmonicKind kind) => kind is HarmonicKind.Pinch or HarmonicKind.Semi ? 24 : 12;

    /// <summary>Semitones a natural harmonic at a fret sounds above the note fretted there; null = the string only thuds there.</summary>
    public static int? NaturalShift(int fret) =>
        Points.Where(p => (int)p.Touch == fret).Select(p => (int?)(p.Above - fret)).FirstOrDefault();

    /// <summary>The overtone and height of a touch point written in frets (12 = half of the string).</summary>
    public static int Above(double touch)
    {
        var best = (Off: double.MaxValue, Overtone: 2);
        for (var n = 2; n <= 8; n++)
            for (var k = 1; k < n; k++)
                if (Math.Abs(-12 * Math.Log2(1 - k / (double)n) - touch) is var off && off < best.Off - 1e-9) best = (off, n);
        return (int)Math.Round(12 * Math.Log2(best.Overtone));
    }

    /// <summary>Where to touch the string for a harmonic, as a tab writes it; null when there is no such place.</summary>
    public static double? Touch(HarmonicKind kind, int shift, int fret)
    {
        var fits = kind == HarmonicKind.Natural
            ? Points.Where(p => p.Above - fret == shift && Math.Abs(p.Touch - fret) < 0.9)
            : Points.Where(p => p.Above == shift);
        return fits.Select(p => (double?)p.Touch).FirstOrDefault();
    }

    /// <summary>Which overtone of the string sounds (2 = its octave).</summary>
    public static int Overtone(NoteStyle style)
    {
        // a natural one belongs to the open string, which lies below the fretted note it is written as
        if (style.Harmonic == HarmonicKind.Natural)
            foreach (var p in Points)
                if (p.Above - (int)p.Touch == style.HarmonicShift) return p.Overtone;
        return Math.Max(2, (int)Math.Round(Math.Pow(2, style.HarmonicShift / 12.0)));
    }
}
