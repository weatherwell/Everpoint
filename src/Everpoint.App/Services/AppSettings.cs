using System.Globalization;
using System.Text.Json;
using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>
/// The interface language (needed before the window is built) and the user's other preferences.
/// Kept in settings.json next to the library; a missing or broken file simply means "defaults".
/// </summary>
public sealed class AppSettings
{
    /// <summary>Languages the interface is translated into (two-letter codes).</summary>
    public static IReadOnlyList<string> Languages { get; } = ["en", "uk", "de", "fr"];

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Everpoint", "settings.json");

    /// <summary>"en", "uk", "de" or "fr"; null = follow the system language.</summary>
    public string? Language { get; set; }

    /// <summary>Tone, colours, tuning, metronome… (see <see cref="Services.Preferences"/>); null = all defaults.</summary>
    public Preferences? Preferences { get; set; }

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static AppSettings Load(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            return File.Exists(file) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(file)) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Logger.Warn($"Settings ignored: {ex.Message}");
            return new();
        }
    }

    public void Save(string? path = null)
    {
        try
        {
            var file = path ?? DefaultPath;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(this, Indented));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Settings not saved: {ex.Message}");
        }
    }

    /// <summary>The chosen language, or the system's one if the interface is translated into it, else English.</summary>
    public string EffectiveLanguage =>
        Language is { } l && Languages.Contains(l) ? l
        : Languages.Contains(CultureInfo.InstalledUICulture.TwoLetterISOLanguageName) ? CultureInfo.InstalledUICulture.TwoLetterISOLanguageName
        : "en";

    /// <summary>Switches every text (resources, number formats stay as they are) to the effective language.</summary>
    public void ApplyLanguage()
    {
        var culture = new CultureInfo(EffectiveLanguage);
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = culture;
        Logger.Info($"Language: {culture.Name}");
    }
}
