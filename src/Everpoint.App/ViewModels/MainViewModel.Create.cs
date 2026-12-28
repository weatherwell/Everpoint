using System.Collections.ObjectModel;
using System.Windows.Input;
using Everpoint.App.Localization;
using Everpoint.Core.Songwriting;
using Everpoint.Core.Storage;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Create: a song written one question at a time. A style (it sets the tone, tuning, key and tempo), a mood (the
/// chords of verse and chorus), how fast, then every part on its own (intro, verse, chorus, bridge, outro and any extra
/// ones: how long, how the guitar plays it), the order of them all, and Build writes the tab and opens it in Play.
/// Another take writes it again with other riffs. Like Technique it covers the work area; the editor keeps its state
/// underneath. Advanced shows the finer choices: the chords of verse and chorus, and the bars one by one.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly ModeItem _create = new(BuildMode.Phrase, Strings.Tab_Create, IsFeatured: true);
    private bool _isCreate;
    private SongStyle _createStyle = SongStyles.All[0];
    private SongMood _createMood = SongStyles.All[0].Moods[0];
    private string _createVerse = SongStyles.All[0].Moods[0].Verse, _createChorus = SongStyles.All[0].Moods[0].Chorus;
    private int _createSeed = Random.Shared.Next(); // a new song every visit; Another take moves it on
    private int _createKey = RandomKey(SongStyles.All[0]);

    /// <summary>A key of the style, by chance: songs don't all come out in E.</summary>
    private static int RandomKey(SongStyle style) => style.Keys[Random.Shared.Next(style.Keys.Count)];

    /// <summary>Create is open.</summary>
    public bool IsCreate => _isCreate;

    /// <summary>A page over the work area is open (Technique or Create): no editor, no neck under it.</summary>
    public bool IsCovered => _isTechnique;

    // ---- The steps: one question at a time, back and forth ----

    private CreateStep _createStep;

    /// <summary>
    /// The steps of this song: the kind of a genre is asked only where the genre has more than one, and every extra
    /// part chosen gets a step of its own.
    /// </summary>
    private IReadOnlyList<CreateStep> StepsNow
    {
        get
        {
            List<CreateStep> steps = [CreateStep.Genre];
            if (SongStyles.All.Count(s => s.Genre == _createStyle.Genre) > 1) steps.Add(CreateStep.Style);
            steps.AddRange([CreateStep.Mood, CreateStep.Tempo, CreateStep.Intro, CreateStep.Verse, CreateStep.Chorus, CreateStep.Bridge,
                CreateStep.Outro, CreateStep.Extras]);
            steps.AddRange(ExtraKinds.Where(k => Part(k).IsChosen).Select(StepOf));
            steps.AddRange([CreateStep.Arrangement, CreateStep.Finish]);
            return steps;
        }
    }

    public CreateStep CurrentCreateStep
    {
        get => _createStep;
        private set
        {
            if (_createStep == value) return;
            if (value == CreateStep.Arrangement) ArrangeIfChanged();
            _createStep = value;
            OnStepsChanged();
        }
    }

    private void OnStepsChanged()
    {
        OnPropertyChanged(nameof(CurrentCreateStep));
        OnPropertyChanged(nameof(IsGenreStep)); OnPropertyChanged(nameof(IsStyleStep)); OnPropertyChanged(nameof(IsMoodStep));
        OnPropertyChanged(nameof(IsPartStep)); OnPropertyChanged(nameof(IsExtrasStep)); OnPropertyChanged(nameof(IsArrangementStep));
        OnPropertyChanged(nameof(IsTempoStep)); OnPropertyChanged(nameof(IsFinishStep)); OnPropertyChanged(nameof(IsNotFinishStep));
        OnPropertyChanged(nameof(CanGoBackInCreate)); OnPropertyChanged(nameof(CreateQuestion)); OnPropertyChanged(nameof(CreateProgress));
        OnPropertyChanged(nameof(CreatePart)); OnPropertyChanged(nameof(ShowsCreateAdvanced));
        OnPropertyChanged(nameof(CreateSummary)); OnPropertyChanged(nameof(CreateSummaryFacts));
    }

    public bool IsGenreStep => _createStep == CreateStep.Genre;
    public bool IsStyleStep => _createStep == CreateStep.Style;
    public bool IsMoodStep => _createStep == CreateStep.Mood;
    public bool IsTempoStep => _createStep == CreateStep.Tempo;
    public bool IsPartStep => KindOf(_createStep) is not null;
    public bool IsExtrasStep => _createStep == CreateStep.Extras;
    public bool IsArrangementStep => _createStep == CreateStep.Arrangement;
    public bool IsFinishStep => _createStep == CreateStep.Finish;
    public bool IsNotFinishStep => _createStep != CreateStep.Finish;
    public bool CanGoBackInCreate => _createStep != CreateStep.Genre;

    /// <summary>How far along, 0 to 100: a quiet bar instead of a row of steps.</summary>
    public double CreateProgress
    {
        get
        {
            var steps = StepsNow.ToList();
            return steps.Count < 2 ? 0 : 100.0 * Math.Max(0, steps.IndexOf(_createStep)) / (steps.Count - 1);
        }
    }

    /// <summary>The question of the step, as the page's heading.</summary>
    public string CreateQuestion => _createStep switch
    {
        CreateStep.Genre => Strings.Create_AskGenre,
        CreateStep.Style => string.Format(Strings.Create_AskStyle, _createStyle.GenreName.ToLowerInvariant()),
        CreateStep.Mood => Strings.Create_AskMood,
        CreateStep.Tempo => Strings.Create_AskTempo,
        CreateStep.Extras => Strings.Create_AskExtras,
        CreateStep.Arrangement => Strings.Create_AskSections,
        CreateStep.Finish => Strings.Create_AskFinish,
        var step => Strings.ResourceManager.GetString("Create_Ask" + step) ?? step.ToString(),
    };

    private ICommand? _createNextCommand, _createBackCommand;

    public ICommand CreateNextCommand => _createNextCommand ??= new RelayCommand(() => MoveCreateStep(1));
    public ICommand CreateBackCommand => _createBackCommand ??= new RelayCommand(() => MoveCreateStep(-1));

    private void MoveCreateStep(int by)
    {
        var steps = StepsNow.ToList();
        var at = Math.Max(0, steps.IndexOf(_createStep));
        CurrentCreateStep = steps[Math.Clamp(at + by, 0, steps.Count - 1)];
    }

    // ---- Advanced: the finer choices, on every step that has them ----

    private bool _isCreateAdvanced;

    /// <summary>The finer choices are shown: the chords of verse and chorus, and the bars of a part one by one.</summary>
    public bool IsCreateAdvanced
    {
        get => _isCreateAdvanced;
        set
        {
            if (!SetField(ref _isCreateAdvanced, value)) return;
            OnPropertyChanged(nameof(ShowsCreateProgressions));
        }
    }

    /// <summary>This step has finer choices (the mood, and every part).</summary>
    public bool ShowsCreateAdvanced => IsMoodStep || IsPartStep;

    public bool ShowsCreateProgressions => _isCreateAdvanced;

    // ---- Genre, its kind ----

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

    public Choice SelectedCreateStyle
    {
        get => CreateStyles.First(c => ReferenceEquals(c.Value, _createStyle));
        set
        {
            if (value?.Value is not SongStyle style || ReferenceEquals(style, _createStyle)) return;
            _createStyle = style;
            _createMood = style.Moods[0];
            _createKey = RandomKey(style);
            ResetParts();
            OnPropertyChanged(nameof(CreateKeys));
            OnPropertyChanged(nameof(SelectedCreateKey));
            OnPropertyChanged(nameof(CreateVerseProgressions));
            OnPropertyChanged(nameof(CreateChorusProgressions));
            OnPropertyChanged(nameof(SelectedCreateStyle));
            OnPropertyChanged(nameof(SelectedCreateGenre));
            OnPropertyChanged(nameof(CreateGenreStyles));
            OnPropertyChanged(nameof(CreateFeels));
            OnPropertyChanged(nameof(SelectedCreateFeel));
            OnPropertyChanged(nameof(CreateStyleHint));
            OnPropertyChanged(nameof(CreateMoods));
            OnPropertyChanged(nameof(SelectedCreateMood));
            OnMoodChanged();
            OnStepsChanged();
        }
    }

    public string CreateStyleHint => _createStyle.Hint;

    // ---- Mood, and (advanced) the chords of verse and chorus ----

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
            TweakCreated();
        }
    }

    /// <summary>A new mood (or style) brings its own chords back.</summary>
    private void OnMoodChanged()
    {
        _createVerse = _createMood.Verse;
        _createChorus = _createMood.Chorus;
        OnPropertyChanged(nameof(CreateMoodHint));
        OnPropertyChanged(nameof(CreateProgressions));
        // the lists stay (they are the style's): a list made anew would keep its old pick and hand it back
        OnPropertyChanged(nameof(SelectedCreateVerse));
        OnPropertyChanged(nameof(SelectedCreateChorus));
    }

    public string CreateMoodHint => _createMood.Hint;

    /// <summary>
    /// The verses that fit: those of every mood of this style (same key, same scale), so a verse can be borrowed; the
    /// mood brings its own. The hint names the mood it comes from.
    /// </summary>
    public IReadOnlyList<Choice> CreateVerseProgressions => (_progressions ??= Progressions()).Verses;
    public IReadOnlyList<Choice> CreateChorusProgressions => (_progressions ??= Progressions()).Choruses;

    private (List<Choice> Verses, List<Choice> Choruses)? _progressionsCache;
    private (List<Choice> Verses, List<Choice> Choruses)? _progressions
    {
        get => _progressionsCache is { } c && ReferenceEquals(_progressionsStyle, _createStyle) ? c : null;
        set { _progressionsCache = value; _progressionsStyle = _createStyle; }
    }
    private SongStyle? _progressionsStyle;

    private (List<Choice>, List<Choice>) Progressions()
    {
        List<Choice> Of(Func<SongMood, string> of) => _createStyle.Moods.DistinctBy(of)
            .Select(m => new Choice(of(m), ChordStep.Label(ChordStep.ParseAll(of(m)), _createStyle.Mode), m.Name)).ToList();
        return (Of(m => m.Verse), Of(m => m.Chorus));
    }

    public Choice? SelectedCreateVerse
    {
        get => CreateVerseProgressions.FirstOrDefault(c => (string)c.Value == _createVerse);
        set
        {
            if (value?.Value is not string verse || verse == _createVerse) return;
            _createVerse = verse;
            OnPropertyChanged(nameof(SelectedCreateVerse));
            OnPropertyChanged(nameof(CreateProgressions));
            TweakCreated();
        }
    }

    public Choice? SelectedCreateChorus
    {
        get => CreateChorusProgressions.FirstOrDefault(c => (string)c.Value == _createChorus);
        set
        {
            if (value?.Value is not string chorus || chorus == _createChorus) return;
            _createChorus = chorus;
            OnPropertyChanged(nameof(SelectedCreateChorus));
            OnPropertyChanged(nameof(CreateProgressions));
            TweakCreated();
        }
    }

    /// <summary>The keys the style can be written in; one of them is chosen by chance for every new song.</summary>
    public IReadOnlyList<Choice> CreateKeys => _createStyle.Keys.Select(k => new Choice(k, _createStyle.KeyName(k), "")).ToList();

    public Choice? SelectedCreateKey
    {
        get => CreateKeys.FirstOrDefault(c => (int)c.Value == _createKey);
        set
        {
            if (value?.Value is not int key || key == _createKey) return;
            _createKey = key;
            OnPropertyChanged(nameof(SelectedCreateKey));
            OnPropertyChanged(nameof(CreateSummary));
            TweakCreated();
        }
    }

    /// <summary>The mood with the chords chosen for it.</summary>
    private SongMood MoodNow => _createMood with { Verse = _createVerse, Chorus = _createChorus };

    /// <summary>"Verse: i – VI – VII – VII · Chorus: VI – VII – i – i".</summary>
    public string CreateProgressions => string.Format(Strings.Create_Progressions,
        MoodNow.VerseLabel(_createStyle.Mode), MoodNow.ChorusLabel(_createStyle.Mode));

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
            TweakCreated();
        }
    }

    // ---- The parts: each kind of section once, with its length and how the guitar plays it ----

    /// <summary>The parts asked one by one, every song: they can be left out where a song does without them.</summary>
    private static readonly SongSectionKind[] MainKinds =
        [SongSectionKind.Intro, SongSectionKind.Verse, SongSectionKind.Chorus, SongSectionKind.Bridge, SongSectionKind.Outro];

    /// <summary>The parts picked on the extras step, each then asked like the others.</summary>
    private static readonly SongSectionKind[] ExtraKinds = [SongSectionKind.PreChorus, SongSectionKind.Interlude, SongSectionKind.Breakdown];

    private readonly Dictionary<SongSectionKind, CreatePartViewModel> _createParts = [];

    private CreatePartViewModel Part(SongSectionKind kind)
    {
        if (_createParts.TryGetValue(kind, out var part)) return part;
        part = new CreatePartViewModel(kind, _createStyle, isExtra: ExtraKinds.Contains(kind));
        part.PropertyChanged += (_, e) =>
        {
            OnPropertyChanged(nameof(CreateSummaryFacts));
            if (e.PropertyName == nameof(CreatePartViewModel.IsChosen)) OnPropertyChanged(nameof(CreateProgress));
            if (e.PropertyName is nameof(CreatePartViewModel.Bars) or nameof(CreatePartViewModel.SelectedTexture)) TweakCreated();
            if (e.PropertyName is nameof(CreatePartViewModel.IsIn)) OnPropertyChanged(nameof(CreateSongParts));
        };
        _createParts[kind] = part;
        return part;
    }

    /// <summary>The part of this step (intro, verse, …), or none.</summary>
    public CreatePartViewModel? CreatePart => KindOf(_createStep) is { } kind ? Part(kind) : null;

    /// <summary>The extra parts to pick from (pre-chorus, interlude, breakdown).</summary>
    public IReadOnlyList<CreatePartViewModel> CreateExtras => ExtraKinds.Select(Part).ToList();

    private static SongSectionKind? KindOf(CreateStep step) => step switch
    {
        CreateStep.Intro => SongSectionKind.Intro,
        CreateStep.Verse => SongSectionKind.Verse,
        CreateStep.Chorus => SongSectionKind.Chorus,
        CreateStep.Bridge => SongSectionKind.Bridge,
        CreateStep.Outro => SongSectionKind.Outro,
        CreateStep.PreChorus => SongSectionKind.PreChorus,
        CreateStep.Interlude => SongSectionKind.Interlude,
        CreateStep.Breakdown => SongSectionKind.Breakdown,
        _ => null,
    };

    private static CreateStep StepOf(SongSectionKind kind) => kind switch
    {
        SongSectionKind.PreChorus => CreateStep.PreChorus,
        SongSectionKind.Interlude => CreateStep.Interlude,
        _ => CreateStep.Breakdown,
    };

    /// <summary>A new style: every part as it starts, nothing extra, and the order made anew.</summary>
    private void ResetParts()
    {
        _createParts.Clear();
        _arrangedFrom = null;
        ArrangeIfChanged();
        OnPropertyChanged(nameof(CreateExtras));
        OnPropertyChanged(nameof(CreatePart));
    }

    private IReadOnlyList<SongSectionKind> PartsIn => MainKinds.Concat(ExtraKinds).Where(k => Part(k).IsIn).ToList();

    // ---- The order: how many of each and what comes after what ----

    /// <summary>The song's sections in order; how long each is and how it's played come from its part.</summary>
    public ObservableCollection<CreateSectionViewModel> CreateSections { get; } = [];

    private string? _arrangedFrom;

    /// <summary>
    /// The order as a song usually goes, made anew only when the parts in it have changed since: an order of one's own
    /// stays as long as it can.
    /// </summary>
    private void ArrangeIfChanged()
    {
        var parts = PartsIn;
        var key = string.Join(",", parts);
        if (key == _arrangedFrom) return;
        _arrangedFrom = key;
        bool Has(SongSectionKind k) => parts.Contains(k);
        List<SongSectionKind> order = [];
        void Add(SongSectionKind k) { if (Has(k)) order.Add(k); }
        Add(SongSectionKind.Intro);
        Add(SongSectionKind.Verse); Add(SongSectionKind.PreChorus); Add(SongSectionKind.Chorus);
        Add(SongSectionKind.Interlude);
        Add(SongSectionKind.Verse); Add(SongSectionKind.PreChorus); Add(SongSectionKind.Chorus);
        if (Has(SongSectionKind.Bridge) || Has(SongSectionKind.Breakdown))
        {
            Add(SongSectionKind.Bridge); Add(SongSectionKind.Breakdown); Add(SongSectionKind.Chorus);
        }
        Add(SongSectionKind.Outro);
        CreateSections.Clear();
        foreach (var kind in order) CreateSections.Add(Section(kind));
        OnPropertyChanged(nameof(CreateSectionKinds));
    }

    /// <summary>The parts that can be added once more: those in the song, but the intro and the outro.</summary>
    public IReadOnlyList<Choice> CreateSectionKinds =>
        PartsIn.Where(k => k is not (SongSectionKind.Intro or SongSectionKind.Outro)).Select(k => new Choice(k, SongBuilder.SectionName(k), "")).ToList();

    private ICommand? _addCreateSectionCommand, _buildSongCommand, _anotherTakeCommand;

    public ICommand AddCreateSectionCommand => _addCreateSectionCommand ??= new RelayCommand(p =>
    {
        if (p is not Choice { Value: SongSectionKind kind }) return;
        // a new verse or chorus goes before the outro, which stays the ending
        var at = CreateSections.Count > 0 && CreateSections[^1].Kind == SongSectionKind.Outro ? CreateSections.Count - 1 : CreateSections.Count;
        CreateSections.Insert(at, Section(kind));
        OnPropertyChanged(nameof(CreateSummaryFacts));
    });

    public ICommand BuildSongCommand => _buildSongCommand ??= new RelayCommand(() => BuildSong(_createSeed));
    public ICommand AnotherTakeCommand => _anotherTakeCommand ??= new RelayCommand(() => BuildSong(++_createSeed));

    private CreateSectionViewModel Section(SongSectionKind kind) => new(Part(kind), s =>
    {
        CreateSections.Remove(s);
        OnPropertyChanged(nameof(CreateSummaryFacts));
    });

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

    // ---- The end: what was chosen, and write it ----

    /// <summary>The sections as they will be written: in order, those whose part is still in the song.</summary>
    private List<SectionPlan> SectionsNow
    {
        get
        {
            ArrangeIfChanged();
            return CreateSections.Where(s => s.Part.IsIn).Select(s => s.Plan).ToList();
        }
    }

    /// <summary>The plan as it is chosen on the page now.</summary>
    public SongPlan CreatePlan(int seed) => new(_createStyle, MoodNow, SectionsNow, seed, _createFeel, Key: _createKey);

    /// <summary>What is chosen so far, on the last step.</summary>
    public string CreateSummary => $"{(_createStyle.GenreName == _createStyle.Name ? _createStyle.Name : $"{_createStyle.GenreName} · {_createStyle.Name}")} · {_createMood.Name} · {_createStyle.KeyName(_createKey)}";

    /// <summary>"Intro 4 · Verse 8 · … — 38 bars, about 1:05 at 140 BPM".</summary>
    public string CreateSummaryFacts
    {
        get
        {
            var sections = SectionsNow;
            var bars = sections.Sum(s => s.Bars);
            var tempo = SongPlan.TempoFor(_createStyle, _createFeel);
            var seconds = (int)Math.Round(bars * 4 * 60.0 / tempo);
            return string.Format(Strings.Create_Facts, string.Join(" · ", sections.Select(s => $"{SongBuilder.SectionName(s.Kind)} {s.Bars}")),
                bars, $"{seconds / 60}:{seconds % 60:00}", tempo);
        }
    }

    /// <summary>Writes the song and opens it in Play, with its tuning and tone (an undo takes the old tab back).</summary>
    private void BuildSong(int seed)
    {
        var plan = CreatePlan(seed);
        if (plan.Sections.Count == 0) return;
        var song = SongBuilder.Build(plan);
        OpenLent(new SavedConstruction(song.Phrase.Title ?? "", song.Phrase) { Tuning = song.Tuning.OpenStringsMidi, Tone = song.ToneId });
        Bpm = song.Phrase.Tempo;
        _createdBand = song.Band; // after the phrase is in: opening it let go of any band before
        OnSongChanged();
        SelectedFeaturedMode = _play;
        OnPropertyChanged(nameof(ShowsSongTweaks));
        OnPropertyChanged(nameof(CreateSongParts));
        Status = string.Format(Strings.Status_SongCreated, song.Phrase.Title);
    }

    // ---- Changes on the go: the written song in Play, written again at once with the same riffs ----

    /// <summary>The song on screen was written in Create: its parts can be changed right there in Play.</summary>
    public bool ShowsSongTweaks => _createdBand is { Count: > 0 } && IsPlayView;

    /// <summary>The parts of the written song, to change in Play.</summary>
    public IReadOnlyList<CreatePartViewModel> CreateSongParts => MainKinds.Concat(ExtraKinds).Select(Part).Where(p => p.IsIn).ToList();

    private int _tweak;

    /// <summary>Something of the written song changed in Play: once the choices rest a moment, it is written again (same seed, same riffs).</summary>
    private async void TweakCreated()
    {
        if (_isCreate || _createdBand is not { Count: > 0 }) return;
        var tweak = ++_tweak;
        await Task.Delay(300);
        if (tweak != _tweak || _isCreate || _createdBand is not { Count: > 0 }) return;
        BuildSong(_createSeed);
    }

    private void SetCreate(bool value)
    {
        if (_isCreate == value) return;
        _isCreate = value;
        if (value) ArrangeIfChanged();
        OnPropertyChanged(nameof(IsCreate));
        OnPropertyChanged(nameof(IsTechnique));
    }
}

/// <summary>The steps of Create, in order (the extra parts' come only when chosen).</summary>
public enum CreateStep { Genre, Style, Mood, Tempo, Intro, Verse, Chorus, Bridge, Outro, Extras, PreChorus, Interlude, Breakdown, Arrangement, Finish }

/// <summary>
/// One kind of part of the song (the intro, the verse, …): how long it is and how the guitar plays it, the same every
/// time it comes. Short, balanced or long, or none where a song can do without it; Advanced sets the bars one by one.
/// </summary>
public sealed class CreatePartViewModel : ViewModelBase
{
    private int _bars;
    private bool _isChosen;
    private Choice _texture;

    public CreatePartViewModel(SongSectionKind kind, SongStyle style, bool isExtra)
    {
        Kind = kind;
        IsExtra = isExtra;
        var (shortBars, balanced, longBars) = kind == SongSectionKind.Outro ? (2, 4, 8) : (4, 8, 12);
        // a song can go without an intro, a bridge or an outro; verse and chorus it needs
        var lengths = new List<Choice>();
        if (kind is not (SongSectionKind.Verse or SongSectionKind.Chorus) && !isExtra) lengths.Add(new Choice(0, Strings.Create_LengthNone, ""));
        lengths.Add(new Choice(shortBars, Strings.Create_LengthShort, string.Format(Strings.Create_Bars, shortBars)));
        lengths.Add(new Choice(balanced, Strings.Create_LengthBalanced, string.Format(Strings.Create_Bars, balanced)));
        lengths.Add(new Choice(longBars, Strings.Create_LengthLong, string.Format(Strings.Create_Bars, longBars)));
        Lengths = lengths;
        _bars = kind == SongSectionKind.Bridge ? shortBars : balanced; // a bridge passes by: short unless asked
        Textures = style.TexturesFor(kind).Select(t => new Choice(t, Everpoint.Core.Localization.Loc.Get("Texture_" + t), "")).ToList();
        _texture = Textures[0];
        LessCommand = new RelayCommand(() => Bars--);
        MoreCommand = new RelayCommand(() => Bars++);
    }

    public SongSectionKind Kind { get; }
    public bool IsExtra { get; }
    public string Name => SongBuilder.SectionName(Kind);
    public string Hint => Strings.ResourceManager.GetString("Create_Extra" + Kind) ?? "";

    /// <summary>An extra part was picked on the extras step.</summary>
    public bool IsChosen
    {
        get => _isChosen;
        set { if (SetField(ref _isChosen, value)) OnPropertyChanged(nameof(IsIn)); }
    }

    /// <summary>It's in the song: it has bars, and an extra one was picked.</summary>
    public bool IsIn => _bars > 0 && (!IsExtra || _isChosen);

    public IReadOnlyList<Choice> Lengths { get; }

    /// <summary>Short, balanced, long or none; nothing when the bars were set one by one to something else.</summary>
    public Choice? SelectedLength
    {
        get => Lengths.FirstOrDefault(c => (int)c.Value == _bars);
        set { if (value is not null) Bars = (int)value.Value; }
    }

    public int Bars
    {
        get => _bars;
        set
        {
            var least = Lengths.Any(c => (int)c.Value == 0) ? 0 : 1;
            if (!SetField(ref _bars, Math.Clamp(value, least, SectionPlan.MaxBars))) return;
            OnPropertyChanged(nameof(BarsText));
            OnPropertyChanged(nameof(SelectedLength));
            OnPropertyChanged(nameof(IsIn));
            OnPropertyChanged(nameof(HasBars));
        }
    }

    public bool HasBars => _bars > 0;
    public string BarsText => string.Format(Strings.Create_Bars, _bars);

    public IReadOnlyList<Choice> Textures { get; }

    public Choice SelectedTexture
    {
        get => _texture;
        set { if (value is not null) SetField(ref _texture, value); }
    }

    public ICommand LessCommand { get; }
    public ICommand MoreCommand { get; }

    public SectionPlan Plan => new(Kind, _bars, (Texture)_texture.Value);
}

/// <summary>One section in the song's order: its part (how long, how it's played), and a way to take it out.</summary>
public sealed class CreateSectionViewModel : ViewModelBase
{
    public CreateSectionViewModel(CreatePartViewModel part, Action<CreateSectionViewModel> remove)
    {
        Part = part;
        RemoveCommand = new RelayCommand(() => remove(this));
        part.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(CreatePartViewModel.Bars)) OnPropertyChanged(nameof(BarsText)); };
    }

    public CreatePartViewModel Part { get; }
    public SongSectionKind Kind => Part.Kind;

    /// <summary>Can be dragged elsewhere: all but the intro and the outro.</summary>
    public bool IsMovable => Kind is not (SongSectionKind.Intro or SongSectionKind.Outro);
    public string Name => Part.Name;
    public string BarsText => Part.BarsText;
    public ICommand RemoveCommand { get; }
    public SectionPlan Plan => Part.Plan;
}
