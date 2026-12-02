using Everpoint.Core.Localization;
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

    /// <summary>A triplet fits three notes in the time of two: triplet ♪ = 1/12, three of them = one beat.</summary>
    public NoteDuration Triplet() => new(Numerator * 2, Denominator * 3);

    [JsonIgnore]
    public bool IsTriplet => Denominator % 3 == 0;

    [JsonIgnore]
    public bool IsDotted => Numerator == 3 && !IsTriplet;

    /// <summary>The plain value without dot or triplet (♩. → ♩, triplet ♪ → ♪).</summary>
    [JsonIgnore]
    public NoteDuration Base =>
        IsTriplet ? new NoteDuration(Numerator * 3, Denominator * 2) :
        IsDotted ? new NoteDuration(1, Denominator / 2) : this;

    [JsonIgnore]
    public NoteDuration Undotted => Base;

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
            var basic = Base.Denominator switch { 1 => "1", 2 => "½", 4 => "♩", 8 => "♪", 16 => "♬", 32 => "32", 64 => "64", _ => ToString() };
            return IsDotted ? basic + "." : IsTriplet ? basic + "³" : basic;
        }
    }

    /// <summary>"Quarter", "Dotted eighth" …</summary>
    [JsonIgnore]
    public string Name
    {
        get
        {
            var basic = Base.Denominator switch
            {
                1 => CoreText.Duration_Whole, 2 => CoreText.Duration_Half, 4 => CoreText.Duration_Quarter,
                8 => CoreText.Duration_Eighth, 16 => CoreText.Duration_Sixteenth, _ => ToString(),
            };
            return IsDotted ? Loc.Format(CoreText.Duration_Dotted, basic)
                : IsTriplet ? Loc.Format(CoreText.Duration_Triplet, basic) : basic;
        }
    }

    public override string ToString() => $"{Numerator}/{Denominator}";

    private static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
}
