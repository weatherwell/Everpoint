namespace Everpoint.Core.Model;

/// <summary>An exact position or length in whole notes. Unlike a <see cref="NoteDuration"/> it can be zero or negative.</summary>
internal readonly record struct Fraction : IComparable<Fraction>
{
    public Fraction(long numerator, long denominator)
    {
        var (a, b) = (Math.Abs(numerator), denominator);
        while (b != 0) (a, b) = (b, a % b);
        Numerator = numerator / a;
        Denominator = denominator / a;
    }

    public long Numerator { get; }
    public long Denominator { get; }

    public static Fraction Zero { get; } = new(0, 1);

    public double Value => Numerator / (double)Denominator;

    public static implicit operator Fraction(NoteDuration d) => new(d.Numerator, d.Denominator);

    public static Fraction operator +(Fraction a, Fraction b) =>
        new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);

    public static Fraction operator -(Fraction a, Fraction b) =>
        new(a.Numerator * b.Denominator - b.Numerator * a.Denominator, a.Denominator * b.Denominator);

    public static bool operator <(Fraction a, Fraction b) => a.CompareTo(b) < 0;
    public static bool operator >(Fraction a, Fraction b) => a.CompareTo(b) > 0;
    public static bool operator <=(Fraction a, Fraction b) => a.CompareTo(b) <= 0;
    public static bool operator >=(Fraction a, Fraction b) => a.CompareTo(b) >= 0;

    public static Fraction Min(Fraction a, Fraction b) => a < b ? a : b;
    public static Fraction Max(Fraction a, Fraction b) => a > b ? a : b;

    public int CompareTo(Fraction other) => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);

    public NoteDuration ToDuration() => Denominator <= int.MaxValue && Numerator <= int.MaxValue
        ? new NoteDuration((int)Numerator, (int)Denominator)
        : new NoteDuration(Math.Max(1, (int)Math.Round(Value * 128)), 128);
}
