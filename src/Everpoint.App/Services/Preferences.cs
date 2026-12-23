using System.Text.Json;
using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>
/// Everything the user sets up in ⚙ and the transport that should still be there next time.
/// A missing value (an older file, or one written by hand) simply keeps the default.
/// </summary>
public sealed class Preferences
{
    public string? Tone { get; set; }
    public int? Volume { get; set; }
    public List<string>? DegreeColors { get; set; }
    public int? VisibleFrets { get; set; }
    /// <summary>Semitones from standard tuning, low E first.</summary>
    public List<int>? Tuning { get; set; }
    public bool? FlipNeck { get; set; }
    public bool? ColoredStrings { get; set; }
    /// <summary>A neck wider than the screen scrolls by itself to the shape and to the playing note.</summary>
    public bool? FollowNotes { get; set; }
    public bool? ShowDegrees { get; set; }
    /// <summary>Plain dots on the neck, nothing written in them.</summary>
    public bool? HideDotLabels { get; set; }
    public string? Theme { get; set; }
    public bool? LogoGlow { get; set; }
    public int? Bpm { get; set; }
    /// <summary>Metronome accent: 4, 3 or 0 (even clicks).</summary>
    public int? Meter { get; set; }
    /// <summary>Upcoming notes on the neck. Under a new name since they are off by default: before, "Auto" was saved for everyone.</summary>
    public string? PreviewNotes { get; set; }
    public bool? CountIn { get; set; }
    public bool? Loop { get; set; }
    /// <summary>Other tracks of an opened song play along.</summary>
    public bool? Band { get; set; }
    public bool? BackingTrack { get; set; }
}

/// <summary>
/// Keeps <see cref="Preferences"/> in settings.json (next to the language). A slider being dragged changes a value
/// many times a second, so writing waits until nothing has changed for half a second; whatever is still waiting
/// is written when the app closes.
/// </summary>
public sealed class PreferencesStore : IDisposable
{
    private readonly string _path;
    private readonly Timer _timer;
    private readonly object _sync = new();
    private readonly bool _enabled;
    private Preferences? _pending;

    /// <param name="enabled">False: always the defaults and nothing is written (tests, screenshots).</param>
    public PreferencesStore(string? path = null, bool enabled = true)
    {
        _path = path ?? AppSettings.DefaultPath;
        _enabled = enabled;
        _timer = new Timer(_ => Flush());
    }

    public Preferences Load() => _enabled ? AppSettings.Load(_path).Preferences ?? new Preferences() : new Preferences();

    /// <summary>Remembers the values; they reach the file shortly.</summary>
    public void Save(Preferences preferences)
    {
        if (!_enabled) return;
        lock (_sync) _pending = preferences;
        _timer.Change(500, Timeout.Infinite);
    }

    public void Flush()
    {
        Preferences? pending;
        lock (_sync) (pending, _pending) = (_pending, null);
        if (pending is null) return;
        var settings = AppSettings.Load(_path); // keeps the language
        settings.Preferences = pending;
        settings.Save(_path);
    }

    public void Dispose()
    {
        _timer.Dispose();
        Flush();
    }
}
