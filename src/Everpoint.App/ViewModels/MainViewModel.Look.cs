using Everpoint.App.Localization;

namespace Everpoint.App.ViewModels;

/// <summary>How the app looks: its colour theme and the glowing logo.</summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// The colour themes, the first one by default: Miami (the turquoise and pinkish red of the pink-blue logo) and
    /// Los Angeles (the original violet and amber).
    /// </summary>
    public IReadOnlyList<Choice> Themes { get; } =
    [
        new(Controls.ColorTheme.Neon, Strings.Theme_Neon, ""),
        new(Controls.ColorTheme.Classic, Strings.Theme_Classic, ""),
    ];

    private Choice? _selectedTheme;

    public Choice SelectedTheme
    {
        get => _selectedTheme ??= Themes[0];
        set { if (value is not null) SetField(ref _selectedTheme, value); }
    }

    private bool _glowsLogo = true;

    /// <summary>The logo in the corner glows and slowly breathes; off for anyone who finds it flickering.</summary>
    public bool GlowsLogo
    {
        get => _glowsLogo;
        set => SetField(ref _glowsLogo, value);
    }
}
