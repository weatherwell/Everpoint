using System.Globalization;

namespace Everpoint.Core.Localization;

/// <summary>
/// Small helpers on top of the generated <see cref="CoreText"/> resources: lookup by a computed key
/// (one key per enum value: "Scale_Dorian"), formatting, plurals and ordinals in the current UI language.
/// </summary>
public static class Loc
{
    private static CultureInfo Culture => CultureInfo.CurrentUICulture;

    /// <summary>The text for a key such as "Scale_Dorian"; a missing key is a programming error.</summary>
    public static string Get(string key) =>
        CoreText.ResourceManager.GetString(key, Culture) ?? throw new KeyNotFoundException($"No text for \"{key}\"");

    /// <summary>A format string from the resources filled with values.</summary>
    public static string Format(string format, params object?[] args) => string.Format(Culture, format, args);

    /// <summary>
    /// "1 bar", "3 bars" — or in Ukrainian "1 такт", "3 такти", "5 тактів". The resource holds the forms
    /// separated by "|": one|many (English) or one|few|many (Ukrainian).
    /// </summary>
    public static string Plural(string forms, int n)
    {
        var f = forms.Split('|');
        var form = f.Length < 3
            ? (n == 1 ? f[0] : f[^1])
            : (n % 10, n % 100) switch
            {
                (1, not 11) => f[0],
                (>= 2 and <= 4, < 12 or > 14) => f[1],
                _ => f[2],
            };
        return string.Format(Culture, form, n);
    }

    /// <summary>"6th" in English; just "6" elsewhere (the resource adds the ending: "6-та струна").</summary>
    public static string Ordinal(int n) =>
        Culture.TwoLetterISOLanguageName != "en" ? n.ToString(Culture)
        : (n % 100) is 11 or 12 or 13 ? $"{n}th"
        : (n % 10) switch { 1 => $"{n}st", 2 => $"{n}nd", 3 => $"{n}rd", _ => $"{n}th" };

    /// <summary>"6th string" / "6-та струна" for a guitarist's string number (1 = thinnest).</summary>
    public static string StringLabel(int number) => Format(CoreText.String_Label, Ordinal(number));

    /// <summary>"6th string" / "6-й струні" — after "on the" / "на".</summary>
    public static string OnString(int number) => Format(CoreText.String_On, Ordinal(number));
}
