using Everpoint.App.Localization;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Technique: the third section of the rail, a short guide to playing technique. It covers the whole work area with
/// text; the editor and theory keep their state underneath and come back as they were.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly ModeItem _technique = new(BuildMode.Note, Strings.Tab_Technique);
    private bool _isTechnique;

    public IReadOnlyList<ModeItem> TechniqueModes => [_technique];

    /// <summary>The three sections in the switch at the top: Editor, Theory, Technique.</summary>
    public IReadOnlyList<ModeItem> Sections => [EditorModes[0], _theory, _technique];

    public bool IsTechnique
    {
        get => _isTechnique;
        private set
        {
            if (!SetField(ref _isTechnique, value)) return;
            if (value)
            {
                StopArpeggio();
                if (PhraseState != PlayState.Stopped) StopPhrase();
            }
            OnPropertyChanged(nameof(IsNotTechnique));
            OnPropertyChanged(nameof(SelectedFeaturedMode));
            OnPropertyChanged(nameof(ShowsPhraseRows));
            OnPropertyChanged(nameof(ShowsVideo));
            OnPropertyChanged(nameof(IsRootPickerActive));
            OnPropertyChanged(nameof(RootPickerOpacity));
            OnPropertyChanged(nameof(ShowsShapeSwitch));
            OnPropertyChanged(nameof(ShowsExploreSwitch));
        }
    }

    public bool IsNotTechnique => !_isTechnique;

    /// <summary>The transport row and the tab strip: the editor, not covered by Technique.</summary>
    public bool ShowsPhraseRows => IsPhraseMode && !_isTechnique;

    public bool IsRootPickerActive => (UsesRoot || (IsVoicingMode && !_voicing.IsEmpty)) && !_isTechnique;
    public bool ShowsShapeSwitch => UsesRoot && !_isTechnique;
    public bool ShowsExploreSwitch => IsExploreAvailable && !_isTechnique;

    // ---- Topics ----

    /// <summary>The topics of the guide in the order to read them; more (upstroke…) come later.</summary>
    public IReadOnlyList<Choice> TechniqueTopics { get; } =
    [
        new(Strings.Technique_PrinciplesText, Strings.Topic_Principles, ""),
        new(Strings.Technique_GuitarText, Strings.Topic_Guitar, ""),
        new(Strings.Technique_PickText, Strings.Topic_Pick, ""),
        new(Strings.Technique_AttackText, Strings.Topic_Attack, ""),
        new(Strings.Technique_LeftHandText, Strings.Topic_LeftHand, ""),
    ];

    public Choice SelectedTopic
    {
        get => _selectedTopic ??= TechniqueTopics[0];
        set { if (value is not null && SetField(ref _selectedTopic, value)) OnPropertyChanged(nameof(TopicText)); }
    }
    private Choice? _selectedTopic;

    /// <summary>The chosen topic's text: "# " starts a heading, "## " a smaller one, "![name]" a photo with its "+ " and "- " lines, **…** is bold, an empty line a gap.</summary>
    public string TopicText => (string)SelectedTopic.Value;
}
