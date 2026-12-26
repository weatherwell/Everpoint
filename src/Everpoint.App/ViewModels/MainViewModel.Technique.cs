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
    public IReadOnlyList<ModeItem> Sections => [_create, _play, EditorModes[0], _theory, _technique];

    public bool IsTechnique
    {
        get => _isTechnique && !_isCreate;
        private set
        {
            if (_isTechnique == value) return;
            _isTechnique = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCovered));
            if (value)
            {
                StopArpeggio();
                if (PhraseState != PlayState.Stopped) StopPhrase();
            }
            OnPropertyChanged(nameof(IsNotTechnique));
            OnPropertyChanged(nameof(SelectedFeaturedMode));
            OnPropertyChanged(nameof(IsPlayView)); OnPropertyChanged(nameof(ShowsSongTweaks));
            OnPropertyChanged(nameof(ShowsEditTools));
            OnPropertyChanged(nameof(ShowsNeck));
            OnPropertyChanged(nameof(SheetRows));
            OnPropertyChanged(nameof(ShowsEditorArea));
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
    public bool ShowsExploreSwitch => IsExploreAvailable && !_isTechnique && !IsPlayView;

    // ---- Topics ----

    /// <summary>The topics of the guide in the order to read them; more (upstroke…) come later.</summary>
    public IReadOnlyList<Choice> TechniqueTopics { get; } =
    [
        new(Strings.Technique_PrinciplesText, Strings.Topic_Principles, ""),
        new(Strings.Technique_GuitarText, Strings.Topic_Guitar, ""),
        new(Strings.Technique_PickText, Strings.Topic_Pick, ""),
        new(Strings.Technique_AttackText, Strings.Topic_Attack, ""),
        new(Strings.Technique_LeftHandText, Strings.Topic_LeftHand, ""),
        new(Strings.Technique_VibratoText, Strings.Topic_Vibrato, ""),
    ];

    /// <summary>
    /// Riff breakdowns, a group of their own under the guide: riffs of our own in the manner of a style, with the
    /// steps, videos slow and at speed, and the tab (a phrase link, as Share makes it) to open in the editor.
    /// </summary>
    /// <summary>A topic's number in the guide's list: "01", "02"…</summary>
    public static readonly Avalonia.Data.Converters.FuncMultiValueConverter<object?, string> TopicNumber =
        new(values => values.ToList() is [var item, System.Collections.IList list] && list.IndexOf(item) is >= 0 and var i ? $"{i + 1:00}" : "");

    /// <summary>The riff breakdown marked "New" in the list: the latest one.</summary>
    public static readonly Avalonia.Data.Converters.FuncValueConverter<Choice?, bool> IsNewRiff =
        new(c => c is not null && c.Label == Strings.Topic_RiffThrash);

    public IReadOnlyList<Choice> RiffTopics { get; } =
    [
        new(Strings.Riff_ThrashText, Strings.Topic_RiffThrash, RiffTabs.Thrash),
    ];

    // ---- Addresses ----

    /// <summary>The topics' parts of the address, in English whatever the language: /technique/vibrato.</summary>
    private static readonly string[] TopicSlugs = ["principles", "guitar", "pick", "attack", "left-hand", "vibrato"];
    private static readonly string[] RiffSlugs = ["thrash-riff"];

    private string SlugOf(Choice topic) =>
        IndexIn(TechniqueTopics, topic) is >= 0 and var i ? TopicSlugs[i] : IndexIn(RiffTopics, topic) is >= 0 and var r ? RiffSlugs[r] : TopicSlugs[0];

    private static int IndexIn(IReadOnlyList<Choice> list, Choice item)
    {
        for (var i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], item)) return i;
        return -1;
    }

    /// <summary>The address of what is open: /editor, /theory or /technique/&lt;topic&gt;.</summary>
    public string Route => _isCreate ? "/create" : _isTechnique ? "/technique/" + SlugOf(SelectedTopic) : _mode == BuildMode.Phrase ? (_isViewing ? "/play" : "/editor") : "/theory";

    /// <summary>The page's title for that address.</summary>
    public string RouteTitle => _isCreate ? $"{Strings.Tab_Create} · Everpoint" : _isTechnique ? $"{SelectedTopic.Label} · {Strings.Tab_Technique} · Everpoint"
        : _mode == BuildMode.Phrase ? "Everpoint: guitar tabs and the fretboard, in your browser" : $"{Strings.Tab_Theory} · Everpoint";

    /// <summary>Opens what an address names; false for an address of nothing (it is left as it is).</summary>
    public bool Navigate(string path)
    {
        var parts = path.Trim('/').ToLowerInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        switch (parts)
        {
            case [] or ["play"]:
                SelectedFeaturedMode = _play;
                return true;
            case ["create"]:
                SelectedFeaturedMode = _create;
                return true;
            case ["editor"]:
                SelectedFeaturedMode = EditorModes[0];
                return true;
            case ["theory"]:
                SelectedFeaturedMode = _theory;
                return true;
            case ["technique", ..]:
                var slug = parts.Length > 1 ? parts[1] : TopicSlugs[0];
                var topic = Array.IndexOf(TopicSlugs, slug) is >= 0 and var i ? TechniqueTopics[i]
                    : Array.IndexOf(RiffSlugs, slug) is >= 0 and var r ? RiffTopics[r] : TechniqueTopics[0];
                SelectedFeaturedMode = _technique;
                SelectedTopic = topic;
                return true;
            default:
                return false;
        }
    }

    public Choice SelectedTopic
    {
        get => _selectedTopic ??= TechniqueTopics[0];
        set
        {
            if (value is null || !SetField(ref _selectedTopic, value)) return;
            OnPropertyChanged(nameof(TopicText));
            OnPropertyChanged(nameof(HasTopicTab));
        }
    }
    private Choice? _selectedTopic;

    /// <summary>The chosen topic's text: "# " starts a heading, "## " a smaller one, "![name]" a photo with its "+ " and "- " lines, **…** is bold, an empty line a gap.</summary>
    public string TopicText => (string)SelectedTopic.Value;

    /// <summary>The open topic is a riff with its tab ready.</summary>
    /// <summary>Where the app starts: the editor, in Edit (not Explore), what is written in it kept.</summary>
    public System.Windows.Input.ICommand GoHomeCommand => _goHomeCommand ??= new RelayCommand(() =>
    {
        IsExploring = false;
        SelectedFeaturedMode = _play;
    });
    private System.Windows.Input.ICommand? _goHomeCommand;

    public bool HasTopicTab => SelectedTopic.Hint.Length > 0;

    /// <summary>The riff's tab in the editor, as a shared link opens.</summary>
    private void OpenTopicTab()
    {
        if (!HasTopicTab) return;
        SelectedFeaturedMode = _play;
        OpenShared(SelectedTopic.Hint);
    }
}

/// <summary>The riffs' tabs: phrase links as Share copies them (the part after #). Empty: not written yet.</summary>
internal static class RiffTabs
{
    public const string Thrash = Everpoint.Core.Storage.FeaturedCatalogue.ThrashRiff;
}
