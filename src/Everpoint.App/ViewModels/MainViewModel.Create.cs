using System.Collections.ObjectModel;
using System.Windows.Input;
using Everpoint.App.Localization;
using Everpoint.Core.Songwriting;
using Everpoint.Core.Storage;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Create: a song written in a few choices. A style (it sets the tone, tuning, key and tempo), a mood (the chords of
/// verse and chorus), the sections with their textures; Build writes the tab and opens it in the editor, Another take
/// writes it again with other riffs. Like Technique it covers the work area; the editor keeps its state underneath.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly ModeItem _create = new(BuildMode.Phrase, Strings.Tab_Create, IsFeatured: true);
    private bool _isCreate;
    private SongStyle _createStyle = SongStyles.All[0];
    private SongMood _createMood = SongStyles.All[0].Moods[0];
    private int _createSeed;

    /// <summary>Create is open.</summary>
    public bool IsCreate => _isCreate;

    /// <summary>A page over the work area is open (Technique or Create): no editor, no neck under it.</summary>
    public bool IsCovered => _isTechnique;

    public IReadOnlyList<Choice> CreateStyles { get; } =
        SongStyles.All.Select(s => new Choice(s, s.GenreName == s.Name ? s.Name : $"{s.GenreName} · {s.Name}", s.Hint)).ToList();

    public Choice SelectedCreateStyle
    {
        get => CreateStyles.First(c => ReferenceEquals(c.Value, _createStyle));
        set
        {
            if (value?.Value is not SongStyle style || ReferenceEquals(style, _createStyle)) return;
            _createStyle = style;
            _createMood = style.Moods[0];
            ResetSections();
            OnPropertyChanged(nameof(SelectedCreateStyle));
            OnPropertyChanged(nameof(CreateStyleHint));
            OnPropertyChanged(nameof(CreateMoods));
            OnPropertyChanged(nameof(SelectedCreateMood));
            OnMoodChanged();
        }
    }

    public string CreateStyleHint => _createStyle.Hint;

    public IReadOnlyList<Choice> CreateMoods => _createStyle.Moods.Select(m => new Choice(m, m.Name, m.Hint)).ToList();

    public Choice? SelectedCreateMood
    {
        get => CreateMoods.FirstOrDefault(c => ReferenceEquals(c.Value, _createMood));
        set
        {
            if (value?.Value is not SongMood mood || ReferenceEquals(mood, _createMood)) return;
            _createMood = mood;
            OnPropertyChanged(nameof(SelectedCreateMood));
            OnMoodChanged();
        }
    }

    private void OnMoodChanged()
    {
        OnPropertyChanged(nameof(CreateMoodHint));
        OnPropertyChanged(nameof(CreateProgressions));
    }

    public string CreateMoodHint => _createMood.Hint;

    /// <summary>"Verse: i – VI – VII – VII · Chorus: VI – VII – i – i".</summary>
    public string CreateProgressions => string.Format(Strings.Create_Progressions,
        _createMood.VerseLabel(_createStyle.Mode), _createMood.ChorusLabel(_createStyle.Mode));

    /// <summary>The song's sections in order, each with its bars and texture.</summary>
    public ObservableCollection<CreateSectionViewModel> CreateSections { get; } = [];

    /// <summary>The kinds of section that can be added.</summary>
    public IReadOnlyList<Choice> CreateSectionKinds { get; } =
        Enum.GetValues<SongSectionKind>().Select(k => new Choice(k, SongBuilder.SectionName(k), "")).ToList();

    private ICommand? _addCreateSectionCommand, _buildSongCommand, _anotherTakeCommand;

    public ICommand AddCreateSectionCommand => _addCreateSectionCommand ??= new RelayCommand(p =>
    {
        if (p is not Choice { Value: SongSectionKind kind }) return;
        // a new verse or chorus goes before the outro, which stays the ending
        var at = CreateSections.Count > 0 && CreateSections[^1].Kind == SongSectionKind.Outro && kind != SongSectionKind.Outro ? CreateSections.Count - 1 : CreateSections.Count;
        CreateSections.Insert(at, Section(new SectionPlan(kind, kind is SongSectionKind.Intro or SongSectionKind.Outro ? 4 : 8, _createStyle.TexturesFor(kind)[0])));
    });

    public ICommand BuildSongCommand => _buildSongCommand ??= new RelayCommand(() => BuildSong(_createSeed));
    public ICommand AnotherTakeCommand => _anotherTakeCommand ??= new RelayCommand(() => BuildSong(++_createSeed));

    private CreateSectionViewModel Section(SectionPlan plan) => new(plan, _createStyle, s => CreateSections.Remove(s));

    private void ResetSections()
    {
        CreateSections.Clear();
        foreach (var plan in _createStyle.DefaultSections()) CreateSections.Add(Section(plan));
    }

    /// <summary>The plan as it is chosen on the page now.</summary>
    public SongPlan CreatePlan(int seed) => new(_createStyle, _createMood, CreateSections.Select(s => s.Plan).ToList(), seed);

    /// <summary>Writes the song and opens it in the editor, with its tuning and tone (an undo takes the old tab back).</summary>
    private void BuildSong(int seed)
    {
        if (CreateSections.Count == 0) ResetSections();
        var song = SongBuilder.Build(CreatePlan(seed));
        OpenLent(new SavedConstruction(song.Phrase.Title ?? "", song.Phrase) { Tuning = song.Tuning.OpenStringsMidi, Tone = song.ToneId });
        Bpm = song.Phrase.Tempo;
        SelectedFeaturedMode = EditorModes[0];
        Status = string.Format(Strings.Status_SongCreated, song.Phrase.Title);
    }

    private void SetCreate(bool value)
    {
        if (_isCreate == value) return;
        _isCreate = value;
        if (value && CreateSections.Count == 0) ResetSections();
        OnPropertyChanged(nameof(IsCreate));
        OnPropertyChanged(nameof(IsTechnique));
    }
}

/// <summary>One section on the Create page: its name, bars (− / +), texture, and a way to take it out.</summary>
public sealed class CreateSectionViewModel : ViewModelBase
{
    private readonly Action<CreateSectionViewModel> _remove;
    private int _bars;
    private Choice _texture;

    public CreateSectionViewModel(SectionPlan plan, SongStyle style, Action<CreateSectionViewModel> remove)
    {
        _remove = remove;
        Kind = plan.Kind;
        _bars = plan.Bars;
        Textures = style.TexturesFor(plan.Kind).Select(t => new Choice(t, Everpoint.Core.Localization.Loc.Get("Texture_" + t), "")).ToList();
        _texture = Textures.FirstOrDefault(t => (Texture)t.Value == plan.Texture) ?? Textures[0];
        LessCommand = new RelayCommand(() => Bars--);
        MoreCommand = new RelayCommand(() => Bars++);
        RemoveCommand = new RelayCommand(() => _remove(this));
    }

    public SongSectionKind Kind { get; }
    public string Name => SongBuilder.SectionName(Kind);
    public IReadOnlyList<Choice> Textures { get; }

    public Choice SelectedTexture
    {
        get => _texture;
        set { if (value is not null) SetField(ref _texture, value); }
    }

    public int Bars
    {
        get => _bars;
        set
        {
            if (SetField(ref _bars, Math.Clamp(value, 1, SectionPlan.MaxBars))) OnPropertyChanged(nameof(BarsText));
        }
    }

    public string BarsText => string.Format(Strings.Create_Bars, _bars);

    public ICommand LessCommand { get; }
    public ICommand MoreCommand { get; }
    public ICommand RemoveCommand { get; }

    public SectionPlan Plan => new(Kind, _bars, (Texture)_texture.Value);
}
