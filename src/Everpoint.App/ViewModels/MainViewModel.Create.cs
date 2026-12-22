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
    private int _createSeed = Random.Shared.Next(); // a new song every visit; Another take moves it on

    /// <summary>Create is open.</summary>
    public bool IsCreate => _isCreate;

    /// <summary>A page over the work area is open (Technique or Create): no editor, no neck under it.</summary>
    public bool IsCovered => _isTechnique;

    // ---- The steps: one question at a time, back and forth ----

    private CreateStep _createStep;

    /// <summary>The steps of this song: the kind of a genre is asked only where the genre has more than one.</summary>
    private IReadOnlyList<CreateStep> StepsNow =>
        SongStyles.All.Count(s => s.Genre == _createStyle.Genre) > 1
            ? [CreateStep.Genre, CreateStep.Style, CreateStep.Mood, CreateStep.Tempo, CreateStep.Sections, CreateStep.Finish]
            : [CreateStep.Genre, CreateStep.Mood, CreateStep.Tempo, CreateStep.Sections, CreateStep.Finish];

    public CreateStep CurrentCreateStep
    {
        get => _createStep;
        private set
        {
            if (!SetField(ref _createStep, value)) return;
            OnStepsChanged();
        }
    }

    private void OnStepsChanged()
    {
        OnPropertyChanged(nameof(CurrentCreateStep));
        OnPropertyChanged(nameof(IsGenreStep)); OnPropertyChanged(nameof(IsStyleStep)); OnPropertyChanged(nameof(IsMoodStep));
        OnPropertyChanged(nameof(IsSectionsStep)); OnPropertyChanged(nameof(IsTempoStep)); OnPropertyChanged(nameof(IsFinishStep)); OnPropertyChanged(nameof(IsNotFinishStep));
        OnPropertyChanged(nameof(CanGoBackInCreate)); OnPropertyChanged(nameof(CreateQuestion)); OnPropertyChanged(nameof(CreateStepItems));
        OnPropertyChanged(nameof(CreateSummary)); OnPropertyChanged(nameof(CreateSummaryFacts));
    }

    public bool IsGenreStep => _createStep == CreateStep.Genre;
    public bool IsStyleStep => _createStep == CreateStep.Style;
    public bool IsMoodStep => _createStep == CreateStep.Mood;
    public bool IsSectionsStep => _createStep == CreateStep.Sections;
    public bool IsTempoStep => _createStep == CreateStep.Tempo;
    public bool IsFinishStep => _createStep == CreateStep.Finish;
    public bool IsNotFinishStep => _createStep != CreateStep.Finish;
    public bool CanGoBackInCreate => _createStep != CreateStep.Genre;

    /// <summary>The question of the step, as the page's heading.</summary>
    public string CreateQuestion => _createStep switch
    {
        CreateStep.Genre => Strings.Create_AskGenre,
        CreateStep.Style => string.Format(Strings.Create_AskStyle, _createStyle.GenreName.ToLowerInvariant()),
        CreateStep.Mood => Strings.Create_AskMood,
        CreateStep.Sections => Strings.Create_AskSections,
        CreateStep.Tempo => Strings.Create_AskTempo,
        _ => Strings.Create_AskFinish,
    };

    /// <summary>The steps in a row above the question: done ones can be clicked to go back to them.</summary>
    public IReadOnlyList<CreateStepItem> CreateStepItems
    {
        get
        {
            var steps = StepsNow;
            var at = steps.ToList().IndexOf(_createStep);
            return steps.Select((s, i) => new CreateStepItem(s, $"{i + 1}. {Strings.ResourceManager.GetString("Create_Step" + s) ?? s.ToString()}",
                i == at, i < at)).ToList();
        }
    }

    private ICommand? _createNextCommand, _createBackCommand, _createGoToCommand;

    public ICommand CreateNextCommand => _createNextCommand ??= new RelayCommand(() => MoveCreateStep(1));
    public ICommand CreateBackCommand => _createBackCommand ??= new RelayCommand(() => MoveCreateStep(-1));

    /// <summary>Back to a step already passed (from the row of steps).</summary>
    public ICommand CreateGoToCommand => _createGoToCommand ??= new RelayCommand(p =>
    {
        if (p is CreateStepItem { IsDone: true } item) CurrentCreateStep = item.Step;
    });

    private void MoveCreateStep(int by)
    {
        var steps = StepsNow.ToList();
        var at = Math.Max(0, steps.IndexOf(_createStep));
        CurrentCreateStep = steps[Math.Clamp(at + by, 0, steps.Count - 1)];
    }

    // ---- Step 1: the genre, step 2: its kind ----

    public IReadOnlyList<Choice> CreateGenres { get; } =
        SongStyles.All.DistinctBy(s => s.Genre).Select(s => new Choice(s.Genre, s.GenreName, s.GenreHint)).ToList();

    public Choice SelectedCreateGenre
    {
        get => CreateGenres.First(c => (string)c.Value == _createStyle.Genre);
        set
        {
            if (value?.Value is not string genre || genre == _createStyle.Genre) return;
            SelectedCreateStyle = CreateStyles.First(c => ((SongStyle)c.Value).Genre == genre);
        }
    }

    public IReadOnlyList<Choice> CreateStyles { get; } = SongStyles.All.Select(s => new Choice(s, s.Name, s.Hint)).ToList();

    /// <summary>The kinds of the chosen genre (metal: heavy and melodic, or thrash and heavier).</summary>
    public IReadOnlyList<Choice> CreateGenreStyles => CreateStyles.Where(c => ((SongStyle)c.Value).Genre == _createStyle.Genre).ToList();

    /// <summary>What is chosen so far, on the last step.</summary>
    public string CreateSummary => $"{(_createStyle.GenreName == _createStyle.Name ? _createStyle.Name : $"{_createStyle.GenreName} · {_createStyle.Name}")} · {_createMood.Name}";

    /// <summary>"Intro 4 · Verse 8 · … — 38 bars, about 1:05 at 140 BPM".</summary>
    public string CreateSummaryFacts
    {
        get
        {
            var bars = CreateSections.Sum(s => s.Bars);
            var tempo = SongPlan.TempoFor(_createStyle, _createFeel);
            var seconds = (int)Math.Round(bars * 4 * 60.0 / tempo);
            return string.Format(Strings.Create_Facts, string.Join(" · ", CreateSections.Select(s => $"{s.Name} {s.Bars}")),
                bars, $"{seconds / 60}:{seconds % 60:00}", tempo);
        }
    }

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
            OnPropertyChanged(nameof(SelectedCreateGenre));
            OnPropertyChanged(nameof(CreateGenreStyles));
            OnPropertyChanged(nameof(CreateFeels));
            OnPropertyChanged(nameof(SelectedCreateFeel));
            OnStepsChanged();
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
            OnPropertyChanged(nameof(CreateSummary));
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
        CreateSections.Insert(at, Section(new SectionPlan(kind, kind is SongSectionKind.Verse or SongSectionKind.Chorus or SongSectionKind.Bridge ? 8 : 4, _createStyle.TexturesFor(kind)[0])));
    });

    public ICommand BuildSongCommand => _buildSongCommand ??= new RelayCommand(() => BuildSong(_createSeed));
    public ICommand AnotherTakeCommand => _anotherTakeCommand ??= new RelayCommand(() => BuildSong(++_createSeed));

    private CreateSectionViewModel Section(SectionPlan plan)
    {
        var section = new CreateSectionViewModel(plan, _createStyle, s => CreateSections.Remove(s));
        section.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CreateSummaryFacts));
        return section;
    }

    private void ResetSections()
    {
        CreateSections.Clear();
        foreach (var plan in _createStyle.DefaultSections()) CreateSections.Add(Section(plan));
    }

    /// <summary>The plan as it is chosen on the page now.</summary>
    public SongPlan CreatePlan(int seed) => new(_createStyle, _createMood, CreateSections.Select(s => s.Plan).ToList(), seed, _createFeel);

    // ---- Tempo: slow, balanced (the style's own) or fast; the note values stay ----

    private TempoFeel _createFeel = TempoFeel.Balanced;

    public IReadOnlyList<Choice> CreateFeels => Enum.GetValues<TempoFeel>().Select(f => new Choice(f,
        Strings.ResourceManager.GetString("Create_Feel" + f) ?? f.ToString(),
        string.Format(Strings.ResourceManager.GetString("Create_FeelInfo" + f) ?? "{0}", SongPlan.TempoFor(_createStyle, f)))).ToList();

    public Choice SelectedCreateFeel
    {
        get => CreateFeels.First(c => (TempoFeel)c.Value == _createFeel);
        set
        {
            if (value?.Value is not TempoFeel feel || feel == _createFeel) return;
            _createFeel = feel;
            OnPropertyChanged(nameof(SelectedCreateFeel));
            OnPropertyChanged(nameof(CreateSummaryFacts));
        }
    }

    // ---- Sections in another order: dragged; the intro stays first and the outro last ----

    /// <summary>Moves a section to another place among those that can move. False when it can't go there.</summary>
    public bool MoveCreateSection(int from, int to)
    {
        if (from < 0 || from >= CreateSections.Count || !CreateSections[from].IsMovable) return false;
        var first = CreateSections.TakeWhile(s => s.Kind == SongSectionKind.Intro).Count();
        var last = CreateSections.Count - 1 - CreateSections.Reverse().TakeWhile(s => s.Kind == SongSectionKind.Outro).Count();
        to = Math.Clamp(to, first, last);
        if (to == from) return false;
        CreateSections.Move(from, to);
        OnPropertyChanged(nameof(CreateSummaryFacts));
        return true;
    }

    /// <summary>Writes the song and opens it in the editor, with its tuning and tone (an undo takes the old tab back).</summary>
    private void BuildSong(int seed)
    {
        if (CreateSections.Count == 0) ResetSections();
        var song = SongBuilder.Build(CreatePlan(seed));
        OpenLent(new SavedConstruction(song.Phrase.Title ?? "", song.Phrase) { Tuning = song.Tuning.OpenStringsMidi, Tone = song.ToneId });
        Bpm = song.Phrase.Tempo;
        _createdBand = song.Band; // after the phrase is in: opening it let go of any band before
        OnSongChanged();
        SelectedFeaturedMode = EditorModes[0];
        Status = string.Format(Strings.Status_SongCreated, song.Phrase.Title);
    }

    private void SetCreate(bool value)
    {
        if (_isCreate == value) return;
        _isCreate = value;
        if (value && CreateSections.Count == 0) ResetSections();
        if (value && _createStep == CreateStep.Finish) CurrentCreateStep = CreateStep.Finish; // back from the editor: the song is still there to write again
        OnPropertyChanged(nameof(IsCreate));
        OnPropertyChanged(nameof(IsTechnique));
    }
}

/// <summary>The steps of Create, in order.</summary>
public enum CreateStep { Genre, Style, Mood, Tempo, Sections, Finish }

/// <summary>A step in the row above the question.</summary>
public sealed record CreateStepItem(CreateStep Step, string Label, bool IsCurrent, bool IsDone);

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

    /// <summary>Can be dragged elsewhere: all but the intro and the outro.</summary>
    public bool IsMovable => Kind is not (SongSectionKind.Intro or SongSectionKind.Outro);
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
