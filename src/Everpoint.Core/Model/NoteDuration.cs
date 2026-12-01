using System.Text.Json.Serialization;

namespace Everpoint.Core.Model;

/// <summary>
/// How long a note lasts, as a fraction of a whole note: 1/4 is a quarter (one beat in 4/4),
/// 3/8 is a dotted quarter. Kept as an exact fraction so bars always add up.
/// </summary>
public readonly record struct NoteDuration
{
    [JsonConstructor]
    public NoteDuration(int numerator, int denominator)
    {
        if (numerator <= 0 || denominator <= 0)
            throw new ArgumentOutOfRangeException(nameof(numerator), "A duration must be positive");
        var gcd = Gcd(numerator, denominator);
        Numerator = numerator / gcd;
        Denominator = denominator / gcd;
    }

    public int Numerator { get; }
    public int Denominator { get; }

    public static NoteDuration Whole => new(1, 1);
    public static NoteDuration Half => new(1, 2);
    public static NoteDuration Quarter => new(1, 4);
    public static NoteDuration Eighth => new(1, 8);
    public static NoteDuration Sixteenth => new(1, 16);

    /// <summary>The basic values, longest first.</summary>
    public static IReadOnlyList<NoteDuration> Basic => [Whole, Half, Quarter, Eighth, Sixteenth];

    /// <summary>A dot adds half the value: ♩. = 3/8.</summary>
    public NoteDuration Dotted() => new(Numerator * 3, Denominator * 2);

    [JsonIgnore]
    public bool IsDotted => Numerator == 3;

    /// <summary>The value without its dot.</summary>
    [JsonIgnore]
    public NoteDuration Undotted => IsDotted ? new NoteDuration(1, Denominator / 2) : this;

    /// <summary>Length in whole notes (1/4 → 0.25).</summary>
    [JsonIgnore]
    public double Value => Numerator / (double)Denominator;

    /// <summary>Milliseconds at a tempo where a quarter note is one beat.</summary>
    public int ToMilliseconds(int bpm) => (int)Math.Round(Value * 4 * 60_000.0 / bpm);

    public static NoteDuration operator +(NoteDuration a, NoteDuration b) =>
        new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);

    /// <summary>
    /// Short symbol with a dot if dotted: "1", "½", "♩", "♪", "♬" (plain characters every font has —
    /// the proper music glyphs for whole/half/sixteenth are missing from most UI fonts).
    /// </summary>
    [JsonIgnore]
    public string Symbol
    {
        get
        {
            var basic = Undotted.Denominator switch { 1 => "1", 2 => "½", 4 => "♩", 8 => "♪", 16 => "♬", _ => ToString() };
            return IsDotted ? basic + "." : basic;
        }
    }

    /// <summary>"Quarter", "Dotted eighth" …</summary>
    [JsonIgnore]
    public string Name
    {
        get
        {
            var basic = Undotted.Denominator switch { 1 => "whole", 2 => "half", 4 => "quarter", 8 => "eighth", 16 => "sixteenth", _ => ToString() };
            return IsDotted ? "dotted " + basic : basic;
        }
    }

    public override string ToString() => $"{Numerator}/{Denominator}";

    private static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
}
