using Avalonia.Media;
using Everpoint.App.Localization;
using Everpoint.App.Services;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.App.ViewModels;

/// <summary>Remembering the user's set-up (tone, colours, tuning, metronome…) between runs.</summary>
public sealed partial class MainViewModel
{
    private readonly PreferencesStore? _preferences;
    private bool _loadingPreferences;

    /// <summary>A change to any of these is written to the settings file.</summary>
    private static readonly HashSet<string> Remembered =
    [
        nameof(SelectedTone), nameof(DotColors), nameof(VisibleFrets), nameof(SelectedTuning), nameof(FlipNeck),
        nameof(ColoredStrings), nameof(FollowNotes), nameof(ShowDegrees), nameof(HidesDotLabels), nameof(SelectedTheme), nameof(GlowsLogo), nameof(Bpm), nameof(SelectedMeter), nameof(SelectedGhostMode),
        nameof(IsCountIn), nameof(IsBandOn), nameof(IsBackingTrack), nameof(Volume),
    ];

    private double _volume = 100;

    /// <summary>How loud everything the app plays is, 0 to 100 (the settings' slider).</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            if (!SetField(ref _volume, Math.Clamp(Math.Round(value), 0, 100))) return;
            _sound?.SetVolume(_volume / 100);
            OnPropertyChanged(nameof(VolumeText));
        }
    }

    public string VolumeText => $"{_volume:0} %";

    private void LoadPreferences()
    {
        if (_preferences is null) return; // tests: always the defaults, nothing written
        var p = _preferences.Load();
        _loadingPreferences = true;
        try
        {
            if (Tones.FirstOrDefault(t => ((Instrument)t.Value).Id == p.Tone) is { } tone) SelectedTone = tone;
            if (p.DegreeColors is { Count: 7 } colors)
                foreach (var slot in ColorSlots)
                    if (Color.TryParse(colors[slot.Degree - 1], out var c)) slot.Color = c;
            UpdateDotColors();
            if (p.VisibleFrets is { } frets) VisibleFrets = frets;
            if (p.Volume is { } volume) Volume = volume;
            if (p.Tuning is { Count: 6 } offsets && offsets.All(o => o is >= -12 and <= 7))
                SetTuning(Tuning.FromOffsets(offsets), retuneNotes: false);
            if (p.FlipNeck is { } flip) FlipNeck = flip;
            if (p.ColoredStrings is { } colored) ColoredStrings = colored;
            if (p.FollowNotes is { } follow) FollowNotes = follow;
            if (p.ShowDegrees is { } degrees) ShowDegrees = degrees;
            if (p.HideDotLabels is { } hide) HidesDotLabels = hide;
            if (Themes.FirstOrDefault(t => (string)t.Value == p.Theme) is { } theme) SelectedTheme = theme;
            if (p.LogoGlow is { } glow) GlowsLogo = glow;
            if (p.Bpm is { } bpm) Bpm = bpm;
            if (Meters.FirstOrDefault(m => (int)m.Value == p.Meter) is { } meter) SelectedMeter = meter;
            if (GhostModes.FirstOrDefault(g => g.Value.ToString() == p.PreviewNotes) is { } ghost) SelectedGhostMode = ghost;
            if (p.CountIn is { } countIn) IsCountIn = countIn;
            if (p.Band is { } band) IsBandOn = band;
            if (p.BackingTrack is { } backing) IsBackingTrack = backing;
            Status = Strings.Status_Ready;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            Logger.Warn($"Preferences partly ignored: {ex.Message}");
        }
        finally
        {
            _loadingPreferences = false;
        }
        PropertyChanged += (_, e) =>
        {
            if (!_loadingPreferences && e.PropertyName is { } name && Remembered.Contains(name)) _preferences.Save(CurrentPreferences());
        };
    }

    private Preferences CurrentPreferences() => new()
    {
        Tone = ((Instrument)(_ownTone ?? SelectedTone).Value).Id,
        DegreeColors = [.. ColorSlots.OrderBy(s => s.Degree).Select(s => s.Color.ToString())],
        VisibleFrets = (int)(_chosenFrets > 0 ? _chosenFrets : VisibleFrets),
        Volume = (int)Volume,
        Tuning = [.. (_ownTuning ?? Board.Tuning.OpenStringsMidi).Zip(Tuning.Standard.OpenStringsMidi, (m, s) => m - s)],
        FlipNeck = FlipNeck,
        ColoredStrings = ColoredStrings,
        FollowNotes = FollowNotes,
        ShowDegrees = ShowDegrees,
        HideDotLabels = HidesDotLabels,
        Theme = (string)SelectedTheme.Value,
        LogoGlow = GlowsLogo,
        Bpm = (int)Bpm,
        Meter = (int)SelectedMeter.Value,
        PreviewNotes = SelectedGhostMode.Value.ToString(),
        CountIn = IsCountIn,
        Band = IsBandOn,
        BackingTrack = IsBackingTrack,
    };

    public System.Windows.Input.ICommand AboutCommand => _aboutCommand ??= new RelayCommand(() => _ = _dialogs?.ShowAboutAsync());
    private System.Windows.Input.ICommand? _aboutCommand;
}
