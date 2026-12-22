using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Everpoint.App.Localization;
using Everpoint.App.ViewModels;
using Everpoint.Core.Localization;
using Everpoint.Core.Model;

namespace Everpoint.Tests;

/// <summary>The translations (Ukrainian, German, French): complete, with the same placeholders, and really used.</summary>
public class LocalizationTests
{
    private static readonly CultureInfo Ukrainian = new("uk");

    public static TheoryData<string> Resources() => new("App", "Core");

    public static TheoryData<string, string> Translations() =>
        new() { { "App", "uk" }, { "Core", "uk" }, { "App", "de" }, { "Core", "de" }, { "App", "fr" }, { "Core", "fr" } };

    private static ResourceManager Manager(string which) => which == "App" ? Strings.ResourceManager : CoreText.ResourceManager;

    private static Dictionary<string, string> Texts(ResourceManager manager, CultureInfo culture) =>
        manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);

    [Theory]
    [MemberData(nameof(Translations))]
    public void Every_text_is_translated_with_the_same_placeholders(string which, string language)
    {
        var english = Texts(Manager(which), CultureInfo.InvariantCulture);
        var ukrainian = Texts(Manager(which), new CultureInfo(language));
        Assert.Equal(english.Keys.Order(), ukrainian.Keys.Order());
        foreach (var (key, text) in english)
        {
            static string[] Holes(string s) => Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().Order().ToArray();
            Assert.True(Holes(text).SequenceEqual(Holes(ukrainian[key])), $"{key}: placeholders differ");
            Assert.False(string.IsNullOrWhiteSpace(ukrainian[key]), key);
        }
    }

    [Theory]
    [MemberData(nameof(Resources))]
    public void Hints_and_moods_start_with_a_capital_letter(string which)
    {
        foreach (var culture in new[] { CultureInfo.InvariantCulture, Ukrainian, new CultureInfo("de"), new CultureInfo("fr") })
            foreach (var (key, text) in Texts(Manager(which), culture))
                if (key.Contains("Mood") || key.Contains("Hint") || key.StartsWith("Tip_") || key.StartsWith("Error_"))
                    Assert.False(char.IsLower(text[0]), $"{culture.Name}/{key}: \"{text}\"");
    }

    [Theory]
    [InlineData(1, "1 такт")]
    [InlineData(3, "3 такти")]
    [InlineData(5, "5 тактів")]
    [InlineData(11, "11 тактів")]
    [InlineData(21, "21 такт")]
    [InlineData(24, "24 такти")]
    public void Ukrainian_plurals(int n, string expected) =>
        InUkrainian(() => Assert.Equal(expected, Loc.Plural(CoreText.Plural_Bar, n)));

    [Theory]
    [InlineData(1, "1 bar")]
    [InlineData(2, "2 bars")]
    public void English_plurals(int n, string expected) => Assert.Equal(expected, Loc.Plural(CoreText.Plural_Bar, n));

    [Fact]
    public void Names_moods_and_errors_come_in_ukrainian()
    {
        InUkrainian(() =>
        {
            Assert.Equal("A мінорна пентатоніка", new Scale(9, ScaleType.MinorPentatonic).Name);
            Assert.Equal("A – чиста квінта", new Interval(9, 7).Name);
            Assert.StartsWith("Am7: A, C, E, G. Сумний", new Chord(9, ChordQuality.Minor, ChordExtension.Seventh).Describe());
            Assert.Equal("6-та струна", ShapeCatalog.For(new Chord(0, ChordQuality.Major))[0].Label);
            Assert.Equal("Фраза - 2 такти", new Phrase([.. Enumerable.Repeat(PhraseStep.Rest(NoteDuration.Whole), 2)]).Name);
            var ex = Assert.Throws<Core.Exceptions.IncompatibleExtensionException>(
                () => new Chord(0, ChordQuality.Major, ChordExtension.Seventh, ChordExtension.MajorSeventh));
            Assert.StartsWith("7 і maj7 не поєднуються", ex.Message);
        });
    }

    [Fact]
    public void Ukrainian_labels_capitalise_only_the_first_word()
    {
        InUkrainian(() =>
        {
            var vm = new MainViewModel();
            Assert.Contains(vm.ScaleTypes, c => c.Label == "Мінорна пентатоніка");
            Assert.Contains(vm.ScaleFamilies, c => c.Label == "Пентатоніки й блюз");
            Assert.Equal("Гама", Strings.Tab_Scale);
        });
        var english = new MainViewModel();
        Assert.Contains(english.ScaleTypes, c => c.Label == "Minor Pentatonic");
    }

    private static void InUkrainian(Action check)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = Ukrainian;
        try { check(); }
        finally { CultureInfo.CurrentUICulture = before; }
    }

    [Fact]
    public void Info_panel_shows_the_mood_without_repeating_name_and_notes()
    {
        Assert.Equal("Blues, rock, a bit sad",
            MainViewModel.WithoutNameAndNotes(new Scale(9, ScaleType.MinorPentatonic).Describe(), "A minor pentatonic"));
        Assert.Equal("Note A4, 440 Hz", MainViewModel.WithoutNameAndNotes("Note A4, 440 Hz", "A")); // nothing to cut
    }
}
