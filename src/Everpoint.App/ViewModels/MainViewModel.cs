using Everpoint.Core.Localization;
using System.Globalization;
using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media;
using Everpoint.App.Controls;
using Everpoint.App.Services;
using Everpoint.App.Localization;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;
using Everpoint.Core.Contracts;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;
using Everpoint.Core.Sound;
using Everpoint.Core.Import;
using Interval = Everpoint.Core.Model.Interval;

namespace Everpoint.App.ViewModels;

/// <summary>What is being built. The sidebar shows Phrase on top, then Scale, Chord, Voicing, Interval, Note.</summary>
public enum BuildMode { Note, Interval, Chord, Scale, Voicing, Phrase }

public sealed partial class MainViewModel : ViewModelBase
{
    private int _root = 9; // A
    private BuildMode _mode = BuildMode.Chord;
    private Choice _selectedQuality;
    private Choice _selectedScale;
    private Choice _selectedScaleFamily;
    private Choice? _selectedPreset;
    private Choice _selectedInterval;
    private bool _showDegrees;
    private string _status = Strings.Status_Ready;
    private MusicElement _current;
    private IReadOnlyList<FretDot> _dots = [];
    private SoundingString? _sounding;
    private Voicing _voicing = Voicing.Empty;
    private Voicing _builtVoicing = Voicing.Empty; // as the user put it together, before it was moved to another root
    private Phrase _phrase = Phrase.Empty;
    private int _selectedStep = -1;
    private int _playingStep = -1;
    private Choice _selectedDuration = null!;
    private bool _isDotted;
    private bool _isTriplet;
    private Choice _selectedMeter = null!;
    private Avalonia.Threading.DispatcherTimer? _cursorTimer;
    private double _visibleFrets = 19;
    /// <summary>"Isolate shape" is remembered per mode; chords and scales start with it on.</summary>
    private readonly Dictionary<BuildMode, bool> _isolateByMode = new() { [BuildMode.Chord] = true, [BuildMode.Scale] = true };
    private IReadOnlyList<ShapeChoice> _shapeOptions = [];
    private ShapeChoice? _selectedShape;
    private string _shapeTitle = "";
    private int _pluckSerial;

    private readonly ISoundService? _sound;
    private readonly IMetronome? _metronome;
    private double _bpm = 100;
    private bool _isMetronomeRunning;
    private IReadOnlyList<Color> _dotColors = [];
    private readonly IElementRepository? _repository;
    private IDialogService? _dialogs;
    private bool _applying; // true while a loaded element is being put into the UI

    /// <param name="sound">Null = silent (design time, tests).</param>
    /// <param name="repository">Null = no library.</param>
    /// <param name="video">Null = no videos (outside a browser).</param>
    public MainViewModel(ISoundService? sound = null, IElementRepository? repository = null, IMetronome? metronome = null,
        PreferencesStore? preferences = null, IVideoPlayer? video = null)
    {
        _preferences = preferences;
        if (video is not null && sound is not null)
        {
            _video = video;
            _sound = _videoSound = new VideoSound(sound, video, metronome);
            video.Changed += OnVideoEvent;
        }
        else _sound = sound;
        _metronome = metronome;
        _repository = repository;
        Board = new Fretboard(fretCount: 24); // the neck picture has 24 frets
        Notes = new(Enumerable.Range(0, 12).Select(pc => new NoteButtonViewModel(pc)));
        ChordQualities = Enum.GetValues<ChordQuality>()
            .Select(q => new Choice(q, TitleCase(q.DisplayName()), q.Mood())).ToList();
        ScaleTypes = Enum.GetValues<ScaleType>()
            .Select(t => new Choice(t, TitleCase(t.DisplayName()), $"{t.Spec().Spelling}. {t.Mood()}")).ToList();
        ScaleFamilies = Enum.GetValues<ScaleFamily>()
            .Select(f => new Choice(f, TitleCase(f.DisplayName()), "")).ToList();
        ChordPresets = Core.Model.ChordPresets.Common
            .Select(p => new Choice(p, p.Symbol, PresetHint(p))).ToList();
        IntervalSizes = Enumerable.Range(1, 12)
            .Select(n => new Interval(0, n))
            .Select(i => new Choice(i.Semitones, TitleCase(i.IntervalName),
                $"{string.Format(Strings.Hint_Semitones, i.Semitones)}. {i.Mood}")).ToList();
        InitTrainer();
        EditorModes = [new ModeItem(BuildMode.Phrase, Strings.Tab_Editor, IsFeatured: true)];
        TheoryModes = [_theory];
        Modes =
        [
            new ModeItem(BuildMode.Scale, Strings.Tab_Scale),
            new ModeItem(BuildMode.Chord, Strings.Tab_Chord),
            new ModeItem(BuildMode.Voicing, Strings.Tab_Voicing),
            new ModeItem(BuildMode.Interval, Strings.Tab_Interval),
            new ModeItem(BuildMode.Note, Strings.Tab_Note),
        ];
        Extensions = new(Enum.GetValues<ChordExtension>().Select(e => new ExtensionChipViewModel(e, OnExtensionToggled)));

        _selectedQuality = ChordQualities[(int)ChordQuality.Minor];
        _selectedScale = ScaleTypes[(int)ScaleType.MinorPentatonic];
        _selectedScaleFamily = ScaleFamilies[(int)ScaleFamily.PentatonicBlues];
        _selectedInterval = IntervalSizes[6]; // perfect fifth

        // Degree colours: darker, saturated tones that sit well on the blue neck — one per degree 1…7.
        Palette = new[]
        {
            "#D9463F", "#E07A35", "#D6B23A", "#3E9E5F", "#2E9FC4", "#4C63E8", "#8A55D9",
            "#D45A99", "#C94F5B", "#2FA39A", "#4E5B85", "#8A8F9C",
        }.Select(h => new PaletteColor(Color.Parse(h))).ToList();
        // rainbow: 1 red … 7 violet — easy to remember
        ColorSlots = new(new[] { "#D9463F", "#E07A35", "#D6B23A", "#3E9E5F", "#2E9FC4", "#4C63E8", "#8A55D9" }
            .Select((hex, i) => new ColorSlotViewModel(i + 1, Color.Parse(hex), Palette, UpdateDotColors)));
        UpdateDotColors();

        ToggleMetronomeCommand = new RelayCommand(ToggleMetronome);
        TuneUpCommand = new RelayCommand(p => Retune(p, +1));
        TuneDownCommand = new RelayCommand(p => Retune(p, -1));
        ClearVoicingCommand = new RelayCommand(() => SetVoicing(Voicing.Empty));
        EditAsVoicingCommand = new RelayCommand(EditAsVoicing);
        // Play only reads the song: what writes in it (keys too) waits for the editor
        AddStepCommand = new RelayCommand(() => { if (!IsPlayView) AddStep(); });
        DeleteStepCommand = new RelayCommand(() => { if (!IsPlayView) DeleteStep(); });
        ClearPhraseCommand = new RelayCommand(() =>
        {
            if (Exploring || IsPlayView) return;
            _origin = null;    // a new phrase from scratch
            StopPhrase();      // nothing left to play
            _song = null; DropCreatedBand();
            SetVideo(null, 0);
            LendTone(null);
            if (_ownTuning is { } own) ApplyTuning(own);
            OnSongChanged();
            SetPhrase(Phrase.Empty.WithMeter(_phrase.BeatsPerBar), -1); // undoable: ⌘Z brings it back
        });
        SelectStepCommand = new RelayCommand(SelectStep);
        UndoCommand = new RelayCommand(() => { if (!IsPlayView) Undo(); });
        RedoCommand = new RelayCommand(() => { if (!IsPlayView) Redo(); });
        StopPhraseCommand = new RelayCommand(StopPhrase);
        _selectedDuration = Durations[2]; // quarter
        _selectedMeter = Meters[0];

        SelectRootCommand = new RelayCommand(p => { if (p is int pc) Root = pc; });
        FretClickedCommand = new RelayCommand(OnFretClicked);
        PlayCommand = new RelayCommand(PlayCurrent);
        SaveCommand = new RelayCommand(async () => await SaveAsync());
        LibraryCommand = new RelayCommand(async () => await OpenLibraryAsync());
        ImportCommand = new RelayCommand(async () => await ImportGuitarProAsync());
        OpenTopicTabCommand = new RelayCommand(OpenTopicTab);

        _current = Build();
        RefreshTuningStrings();
        Refresh();
        LoadPreferences();
    }

    /// <summary>
    /// List labels: "natural minor" → "Natural Minor" in English; other languages only capitalise the first letter
    /// ("Мінорна пентатоніка"), as their rules say. Names like "E minor pentatonic" stay as they are.
    /// </summary>
    private static string TitleCase(string text)
    {
        var culture = CultureInfo.CurrentUICulture;
        if (culture.TwoLetterISOLanguageName != "en")
            return text.Length == 0 ? text : char.ToUpper(text[0], culture) + text[1..];
        return string.Join(' ', text.Split(' ').Select(w => w.Length > 0 && char.IsLetter(w[0]) ? char.ToUpperInvariant(w[0]) + w[1..] : w)); // "4th" stays "4th"
    }

    public Fretboard Board { get; private set; }

    // ---- Tuning ----

    public ObservableCollection<Tuning> Tunings { get; } = new(Tuning.Presets);

    /// <summary>One entry per string (6th … 1st) for the ▲/▼ editor.</summary>
    public ObservableCollection<TuningStringViewModel> TuningStrings { get; } = [];

    public Tuning SelectedTuning
    {
        get => Board.Tuning;
        set { if (value is not null && !value.SameAs(Board.Tuning)) SetTuning(value); }
    }

    /// <summary>Retunes the neck: every position, dot and click now follows the new open strings.</summary>
    /// <param name="retuneNotes">
    /// Move the notes of the current voicing / phrase to the new tuning (same pitch, other fret). If one of them
    /// can't be played there (lower than the open string), the tuning is not changed and the reason is shown.
    /// </param>
    public bool SetTuning(Tuning tuning, bool retuneNotes = true)
    {
        if (!_loadingPreferences) _ownTuning = null; // another tuning on purpose
        Voicing voicing = _voicing;
        Phrase phrase = _phrase;
        Phrase? playing = _playingPhrase;
        if (retuneNotes)
        {
            try
            {
                voicing = Retuning.Apply(_voicing, tuning, Board.FretCount);
                phrase = Retuning.Apply(_phrase, tuning, Board.FretCount);
                playing = _playingPhrase is null ? null : Retuning.Apply(_playingPhrase, tuning, Board.FretCount);
            }
            catch (UnplayableNoteException ex)
            {
                Status = ex.Message;
                Logger.Warn(ex.Message);
                OnPropertyChanged(nameof(SelectedTuning)); // the list jumps back to the current tuning
                RefreshTuningStrings();
                return false;
            }
        }

        // a tuning that isn't a preset gets its own entry in the list
        var known = Tunings.FirstOrDefault(t => t.SameAs(tuning));
        if (known is null)
        {
            foreach (var extra in Tunings.Where(t => !Tuning.Presets.Contains(t)).ToList()) Tunings.Remove(extra);
            Tunings.Add(tuning);
            known = tuning;
        }
        Board = new Fretboard(known, Board.FretCount);
        _voicing = _builtVoicing = voicing;
        _phrase = phrase;
        if (playing is not null) { _playingPhrase = playing; StartPhraseCursor(); } // highlight the new frets
        OnPropertyChanged(nameof(Board));
        OnPropertyChanged(nameof(SelectedTuning));
        OnPropertyChanged(nameof(PhraseSteps));
        RefreshTuningStrings();
        if (_mode == BuildMode.Voicing) Current = _voicing;
        else if (_mode == BuildMode.Phrase) Current = _phrase;
        else Refresh();
        Status = string.Format(Strings.Status_Tuned, known);
        Logger.Info($"Tuning: {known}");
        return true;
    }

    /// <summary>Open-string note names, low string first (written left of the nut in the "whole string" mode).</summary>
    public IReadOnlyList<string> OpenStringNames =>
        Board.Tuning.OpenStringsMidi.Select(m => NoteNames.ToName(m % 12)).ToList();

    private void RefreshTuningStrings()
    {
        OnPropertyChanged(nameof(OpenStringNames));
        TuningStrings.Clear();
        var offsets = Board.Tuning.OffsetsFromStandard;
        for (var s = 0; s < Board.StringCount; s++)
            TuningStrings.Add(new TuningStringViewModel(s, NoteNames.ToName(Board.Tuning.OpenStringsMidi[s] % 12), offsets[s]));
        OnPropertyChanged(nameof(TuningNotes));
    }

    /// <summary>"E A D G B E": the open strings, low to high, as the tuning's button shows them.</summary>
    public string TuningNotes => string.Join(" ", TuningStrings.Select(s => s.Note));

    public ICommand TuneUpCommand { get; private set; } = null!;
    public ICommand TuneDownCommand { get; private set; } = null!;

    private void Retune(object? p, int delta)
    {
        if (p is not int stringIndex) return;
        var offsets = Board.Tuning.OffsetsFromStandard.ToArray();
        offsets[stringIndex] += delta;
        try
        {
            SetTuning(Tuning.FromOffsets(offsets));
        }
        catch (ArgumentOutOfRangeException)
        {
            // past the limit: ignore the click
        }
    }
    public ObservableCollection<NoteButtonViewModel> Notes { get; }
    /// <summary>The sidebar: the editor (phrases and songs), a line, and Theory, which holds the five reference sections.</summary>
    public IReadOnlyList<ModeItem> EditorModes { get; }
    public IReadOnlyList<ModeItem> TheoryModes { get; }

    /// <summary>The theory sections (scale, chord, custom chord, interval, note): a row of pills in the editor.</summary>
    public IReadOnlyList<ModeItem> Modes { get; }

    private readonly ModeItem _theory = new(BuildMode.Scale, Strings.Tab_Theory);
    private BuildMode _lastTheoryMode = BuildMode.Scale;

    /// <summary>Selection in the sidebar: Phrase, or Theory for any of its sections (back to the one used last).</summary>
    public ModeItem? SelectedFeaturedMode
    {
        get => _isCreate ? _create : _isTechnique ? _technique : _mode == BuildMode.Phrase ? (_isViewing ? _play : EditorModes[0]) : _theory;
        set
        {
            if (value is null) return;
            var create = ReferenceEquals(value, _create);
            SetCreate(create);
            IsTechnique = create || ReferenceEquals(value, _technique); // both cover the work area
            if (_isTechnique) { OnPropertyChanged(nameof(SelectedFeaturedMode)); return; }
            if (value.Mode == BuildMode.Phrase) IsViewing = ReferenceEquals(value, _play);
            ModeIndex = (int)(ReferenceEquals(value, _theory) ? _lastTheoryMode : value.Mode);
            OnPropertyChanged(nameof(SelectedFeaturedMode));
        }
    }

    // ---- Play: the song read and played, as a player and a sheet; Edit: the same song with the editor around it ----

    private readonly ModeItem _play = new(BuildMode.Phrase, Strings.Tab_Play);
    private bool _isViewing; // the app opens in Play (its address "/" leads there); a new view model, as in tests, is in the editor

    /// <summary>The song is only read and played: no editor, no file rail, the sheet on top (in the editor's section).</summary>
    public bool IsViewing
    {
        get => _isViewing;
        set
        {
            if (!SetField(ref _isViewing, value)) return;
            if (value) IsExploring = false; // its dimmed tab would be of no use here
            OnPropertyChanged(nameof(IsPlayView)); OnPropertyChanged(nameof(ShowsSongTweaks));
            SelectFirstInPlay();
            OnPropertyChanged(nameof(ShowsEditTools));
            OnPropertyChanged(nameof(ShowsNeck));
            OnPropertyChanged(nameof(SheetRows));
            OnPropertyChanged(nameof(ShowsEditorArea));
            OnPropertyChanged(nameof(SelectedFeaturedMode));
            OnPropertyChanged(nameof(ShowsExploreSwitch));
        }
    }

    /// <summary>Play always has a note in hand (the cursor at the start): the fingering menu works on it at once.</summary>
    private void SelectFirstInPlay()
    {
        if (IsPlayView && _selectedStep < 0 && _phrase.Steps.Count > 0) SelectedStep = 0;
    }

    /// <summary>Play is open (the editor's section, read only).</summary>
    public bool IsPlayView => _isViewing && _mode == BuildMode.Phrase && !_isTechnique;

    /// <summary>The editor and the song's card above the neck: not in Play, not in Technique.</summary>
    public bool ShowsEditorArea => !_isTechnique && !IsPlayView;

    private bool _isNeckHidden;

    /// <summary>Play with the neck put away: the sheet gets its room, up to five rows.</summary>
    public bool IsNeckHidden
    {
        get => _isNeckHidden;
        set
        {
            if (!SetField(ref _isNeckHidden, value)) return;
            OnPropertyChanged(nameof(ShowsNeck));
            OnPropertyChanged(nameof(SheetRows));
        }
    }

    /// <summary>The neck: everywhere but Technique, and in Play unless put away.</summary>
    public bool ShowsNeck => _isStage || !_isTechnique && !(IsPlayView && _isNeckHidden);

    /// <summary>How many rows of the sheet are in view at most.</summary>
    public int SheetRows => IsPlayView && _isNeckHidden ? 5 : 3;

    /// <summary>The tools that write in the phrase (in the playback bar): the editor only.</summary>
    public bool ShowsEditTools => IsPhraseMode && !IsPlayView;

    /// <summary>Selection among the theory sections (null while Phrase is on).</summary>
    public ModeItem? SelectedMode
    {
        get => Modes.FirstOrDefault(m => m.Mode == _mode);
        set { if (value is not null) ModeIndex = (int)value.Mode; }
    }
    public IReadOnlyList<Choice> ChordQualities { get; }
    public IReadOnlyList<Choice> ScaleTypes { get; }

    /// <summary>Scale families for the first row of the scale picker (Major modes, Pentatonic &amp; blues …).</summary>
    public IReadOnlyList<Choice> ScaleFamilies { get; }

    /// <summary>The scales of the selected family: the second row of the picker.</summary>
    public IReadOnlyList<Choice> ScaleTypesInFamily =>
        ScaleTypes.Where(c => ((ScaleType)c.Value).Family() == (ScaleFamily)_selectedScaleFamily.Value).ToList();

    /// <summary>Common chords in one click (maj7, m7♭5, 7♯9 …): they set the type and the extensions together.</summary>
    public IReadOnlyList<Choice> ChordPresets { get; }

    private static string PresetHint(ChordPreset preset)
    {
        var chord = new Chord(0, preset.Quality, preset.Extensions);
        var degrees = string.Join(" ", chord.GetPitchClasses().Select(chord.GetDegreeLabel)
            .OrderBy(label => Degrees.Semitones(label.Replace("maj", ""))));
        return $"{degrees}. {chord.Quality.Mood()}";
    }
    public IReadOnlyList<Choice> IntervalSizes { get; }
    public ObservableCollection<ExtensionChipViewModel> Extensions { get; }

    public ICommand SelectRootCommand { get; }
    public ICommand FretClickedCommand { get; }
    public ICommand PlayCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand LibraryCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand OpenTopicTabCommand { get; }

    /// <summary>Opens a Guitar Pro file, lets the user pick a track and shows it as a phrase.</summary>
    private async Task ImportGuitarProAsync()
    {
        if (_dialogs is null) return;
        var path = await _dialogs.PickGuitarProFileAsync();
        if (path is null) return;
        try
        {
            var file = GuitarProFile.Open(path);
            var playable = file.Tracks.Where(t => t.IsSixStringGuitar).ToList();
            // the first guitar opens at once (another is a click away in the header); the list only says why none can
            int? track = playable.Count > 0 ? playable[0].Index : await _dialogs.PickTrackAsync(
                file.Artist is null ? file.Title : $"{file.Artist} – {file.Title}", file.Tracks);
            if (track is null) return;
            OpenSong(file, track.Value);
            AddSongToLibrary(path, track.Value);
        }
        catch (EverpointException ex)
        {
            Logger.Error("Guitar Pro import failed", ex);
            Status = ex.Message;
        }
    }

    // ---- The opened song: switch tracks while it plays ----

    private GuitarProFile? _song;
    private Choice? _selectedTrack;

    public IReadOnlyList<Choice> TrackChoices { get; private set; } = [];
    public bool HasSong => _song is not null && IsPhraseMode;

    /// <param name="saved">The track as the user saved it, when it isn't to be read from the file.</param>
    /// <param name="savedTuning">The open strings its frets are for.</param>
    public void OpenSong(GuitarProFile file, int track, Phrase? saved = null, IReadOnlyList<int>? savedTuning = null)
    {
        SetVideo(null, 0); // the one before had its own
        LendTone(null);
        _song = file;
        DropCreatedBand();
        ApplyTuning(savedTuning ?? file.Tracks[track].Tuning);
        TrackChoices = file.Tracks.Where(t => t.IsSixStringGuitar).Select(t => new Choice(t.Index, t.Name, t.InstrumentType)).ToList();
        _selectedTrack = TrackChoices.FirstOrDefault(c => (int)c.Value == track);
        OnPropertyChanged(nameof(TrackChoices));
        OnPropertyChanged(nameof(SelectedTrack));
        OnSongChanged();
        ImportPhrase(saved ?? file.ToPhrase(track));
        RevealFirstNotes();
    }

    /// <summary>Another track of the same song: same bars, so playback carries on from the same place.</summary>
    public Choice? SelectedTrack
    {
        get => _selectedTrack;
        set
        {
            if (value is null || _song is null || !SetField(ref _selectedTrack, value)) return;
            ApplyTuning(_song.Tracks[(int)value.Value].Tuning);
            RefreshMix();
            var phrase = _song.ToPhrase((int)value.Value);
            var selected = SelectedStep;
            SetPhrase(phrase, Math.Min(selected, phrase.Steps.Count - 1));
            ResetPhraseHistory();
            Status = string.Format(Strings.Status_Imported, phrase.Name, phrase.BarCount, phrase.Tempo);
            ClearRange();
            _playOffset = 0;
            if (PhraseState != PlayState.Stopped) _ = RestartPhraseAsync(phrase.WithTempo((int)Bpm));
            else RevealFirstNotes();
        }
    }

    /// <summary>The neck takes the track's tuning (Drop D, E♭ …) so positions and note names match the file.</summary>
    private void ApplyTuning(IReadOnlyList<int> strings)
    {
        if (strings.Count != Board.StringCount || strings.SequenceEqual(Board.Tuning.OpenStringsMidi)) return;
        var offsets = strings.Zip(Tuning.Standard.OpenStringsMidi, (m, s) => m - s).ToList();
        SetTuning(offsets.All(o => o is >= -12 and <= 7) ? Tuning.FromOffsets(offsets) : new Tuning(Strings.Tuning_FromFile, strings.ToArray()),
            retuneNotes: false); // the song's notes come with this tuning
    }

    // ---- What the info panel shows for a phrase / song ----

    /// <summary>"Metallica – Enter Sandman", or the phrase's own name.</summary>
    public string SongTitle => _song is { } song
        ? (song.Artist is null ? song.Title : $"{song.Artist} – {song.Title}")
        : _phrase.Title ?? (_phrase.IsEmpty ? Strings.Tab_Phrase : _phrase.Name);

    public string TrackName => _song is not null ? SelectedTrack?.Label ?? "" : "";

    /// <summary>"123 BPM · 4/4 · 174 bars".</summary>
    public string PhraseFacts
    {
        get
        {
            var meters = _phrase.Bars is { Count: > 0 } bars
                ? string.Join(", ", bars.Select(b => b.ToString()).Distinct().Take(3))
                : $"{_phrase.BeatsPerBar}/4";
            var barCount = _phrase.IsEmpty ? 0 : _phrase.BarCount;
            return string.Format(Strings.Phrase_Facts, (int)Math.Round(Bpm * TempoScaleHere), meters, Loc.Plural(CoreText.Plural_Bar, barCount));
        }
    }

    /// <summary>"BPM      4/4      10 bars": the facts after the tempo, which is a field of its own.</summary>
    public string PhraseMeterFacts
    {
        get
        {
            var meters = _phrase.Bars is { Count: > 0 } bars
                ? string.Join(", ", bars.Select(b => b.ToString()).Distinct().Take(3))
                : $"{_phrase.BeatsPerBar}/4";
            var barCount = _phrase.IsEmpty ? 0 : _phrase.BarCount;
            return $"BPM      {meters}      {Loc.Plural(CoreText.Plural_Bar, barCount)}";
        }
    }

    /// <summary>
    /// The tempo as shown in the info panel, typed over: 40 to 220 BPM, anything else (or not a number) puts the shown one
    /// back. It is the metronome's tempo as well.
    /// </summary>
    public string TempoField
    {
        get => ((int)Math.Round(Bpm * TempoScaleHere)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        set
        {
            if (int.TryParse(value?.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var bpm)
                && bpm >= ClickTrackRenderer.MinBpm && bpm <= ClickTrackRenderer.MaxBpm)
                Bpm = bpm / TempoScaleHere;
            OnPropertyChanged(); // a refused number gives way to the tempo again
        }
    }

    private ICommand? _tempoUpCommand, _tempoDownCommand;
    public ICommand TempoUpCommand => _tempoUpCommand ??= new RelayCommand(() => StepTempo(1));
    public ICommand TempoDownCommand => _tempoDownCommand ??= new RelayCommand(() => StepTempo(-1));

    private void StepTempo(int by)
    {
        var shown = (int)Math.Round(Bpm * TempoScaleHere) + by;
        if (shown >= ClickTrackRenderer.MinBpm && shown <= ClickTrackRenderer.MaxBpm) Bpm = shown / TempoScaleHere;
    }

    private void OnPhraseInfoChanged()
    {
        OnPropertyChanged(nameof(SongTitle));
        OnPropertyChanged(nameof(TrackName));
        OnPropertyChanged(nameof(PhraseFacts)); OnPropertyChanged(nameof(TempoField)); OnPropertyChanged(nameof(PhraseMeterFacts));
    }

    /// <summary>Shows an imported phrase: phrase mode, its tempo, first step selected.</summary>
    public void ImportPhrase(Phrase phrase)
    {
        StopPhrase();
        Bpm = phrase.Tempo;
        SetPhrase(phrase, phrase.Steps.Count > 0 ? 0 : -1);
        ResetPhraseHistory();
        Status = string.Format(Strings.Status_Imported, phrase.Name, phrase.BarCount, phrase.Tempo);
        Logger.Info($"Imported {phrase.Name}: {phrase.Steps.Count} steps, {phrase.BarCount} bars");
    }

    /// <summary>Set by the window once it exists (dialogs need an owner window).</summary>
    public void AttachDialogs(IDialogService dialogs) => _dialogs = dialogs;

    public int Root
    {
        get => _root;
        set
        {
            if (value == _root) return;
            // A voicing keeps its shape: picking another root slides it along the neck. Always from the shape as it was
            // built, so trying root after root never walks it away, and its own root brings it back exactly.
            if (_mode == BuildMode.Voicing && !_applying && !_voicing.IsEmpty)
                _voicing = _builtVoicing.MovedTo(value, Board, (int)VisibleFrets);
            if (_mode == BuildMode.Phrase && !_applying && !_phrase.IsEmpty)
            {
                _phrase = (Phrase)_phrase.Transpose(new Note(value));
                OnPropertyChanged(nameof(PhraseSteps));
            }
            if (SetField(ref _root, value)) Rebuild();
        }
    }

    public int ModeIndex
    {
        get => (int)_mode;
        set
        {
            if (value < 0 || !SetField(ref _mode, (BuildMode)value)) return;
            if (_mode != BuildMode.Phrase) _lastTheoryMode = _mode;
            OnPropertyChanged(nameof(IsNoteMode));
            OnPropertyChanged(nameof(IsChordMode));
            OnPropertyChanged(nameof(IsScaleMode));
            OnPropertyChanged(nameof(IsIntervalMode));
            OnPropertyChanged(nameof(IsVoicingMode));
            OnPropertyChanged(nameof(IsPhraseMode));
            OnPropertyChanged(nameof(IsNotPhraseMode));
            OnPropertyChanged(nameof(UsesRoot));
            OnPropertyChanged(nameof(SelectedFeaturedMode));
            OnPropertyChanged(nameof(IsPlayView)); OnPropertyChanged(nameof(ShowsSongTweaks));
            OnPropertyChanged(nameof(ShowsEditTools));
            OnPropertyChanged(nameof(ShowsNeck));
            OnPropertyChanged(nameof(SheetRows));
            OnPropertyChanged(nameof(ShowsEditorArea));
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(IsolateShape));
            OnPropertyChanged(nameof(IsShapePickerVisible));
            OnPropertyChanged(nameof(RootPickerOpacity));
            OnPropertyChanged(nameof(IsRootPickerActive));
            OnPropertyChanged(nameof(ShowsShapeSwitch));
            OnPropertyChanged(nameof(ShowsExploreSwitch));
            OnPropertyChanged(nameof(ShowsPhraseRows));
            OnPropertyChanged(nameof(ShowsVideo));
            OnPropertyChanged(nameof(PhraseLaneOpacity));
            OnPropertyChanged(nameof(PlayButtonText));
            OnSongChanged();
            OnPropertyChanged(nameof(CanEditAsVoicing));
            OnPropertyChanged(nameof(AddButtonSpan));
            OnPropertyChanged(nameof(CanArpeggiate));
            OnPropertyChanged(nameof(CanReverse));
            OnExploringChanged();
            if (IsPhraseMode) StopArpeggio();
            Rebuild();
        }
    }

    public bool IsNoteMode => _mode == BuildMode.Note;
    public bool IsChordMode => _mode == BuildMode.Chord;
    public bool IsScaleMode => _mode == BuildMode.Scale;
    public bool IsIntervalMode => _mode == BuildMode.Interval;
    public bool IsVoicingMode => _mode == BuildMode.Voicing;
    public bool IsPhraseMode => _mode == BuildMode.Phrase;
    public bool IsNotPhraseMode => !IsPhraseMode;

    /// <summary>
    /// "Isolate shape" only makes sense when the notes are derived from a root (note, chord, scale, interval).
    /// Voicings and phrases are exact positions you place yourself.
    /// </summary>
    public bool UsesRoot => _mode is BuildMode.Note or BuildMode.Chord or BuildMode.Scale or BuildMode.Interval;

    /// <summary>Faint while there is nothing to move: a voicing without a single note.</summary>
    public double RootPickerOpacity => IsRootPickerActive ? 1 : 0.4;

    public double PhraseLaneOpacity => Exploring ? 0.35 : 1;
    public bool IsLaneActive => IsPhraseMode && !Exploring;

    // ---- Phrases (melodies with rhythm) ----

    public IReadOnlyList<Choice> Durations { get; } = NoteDuration.Basic
        .Select(d => new Choice(d, $"{d.Symbol}  {char.ToUpperInvariant(d.Name[0])}{d.Name[1..]}", DurationHint(d))).ToList();

    private static string DurationHint(NoteDuration d) => d.Denominator switch
    {
        1 => Strings.DurationHint_1,
        2 => Strings.DurationHint_2,
        4 => Strings.DurationHint_4,
        8 => Strings.DurationHint_8,
        _ => Strings.DurationHint_16,
    };

    /// <summary>Duration for new steps; changing it also changes the selected step.</summary>
    public Choice SelectedDuration
    {
        get => _selectedDuration;
        set
        {
            if (value is null || !SetField(ref _selectedDuration, value)) return;
            ApplyDurationToSelectedStep();
        }
    }

    /// <summary>Dotted note: one and a half times longer.</summary>
    public bool IsDotted
    {
        get => _isDotted;
        set
        {
            if (!SetField(ref _isDotted, value)) return;
            if (value && _isTriplet) { _isTriplet = false; OnPropertyChanged(nameof(IsTriplet)); } // one or the other
            ApplyDurationToSelectedStep();
        }
    }

    /// <summary>Triplet: three notes in the time of two.</summary>
    public bool IsTriplet
    {
        get => _isTriplet;
        set
        {
            if (!SetField(ref _isTriplet, value)) return;
            if (value && _isDotted) { _isDotted = false; OnPropertyChanged(nameof(IsDotted)); }
            ApplyDurationToSelectedStep();
        }
    }

    public NoteDuration CurrentDuration
    {
        get
        {
            var d = (NoteDuration)SelectedDuration.Value;
            return IsDotted ? d.Dotted() : IsTriplet ? d.Triplet() : d;
        }
    }

    /// <summary>The selected step continues the previous one's notes (a tie).</summary>
    public bool IsTied
    {
        get => HasSelectedStep && _phrase.Steps[SelectedStep].Tied;
        set
        {
            if (Exploring || !HasSelectedStep || value == IsTied) return;
            SetPhrase(_phrase.SetTied(SelectedStep, value), SelectedStep);
            OnPropertyChanged();
        }
    }

    public bool CanTie => HasSelectedStep && SelectedStep > 0 && !IsMultiSelected;

    // ---- Meter (metronome accents and phrase bars) ----

    public IReadOnlyList<Choice> Meters { get; } =
    [
        new(4, "4/4", Strings.MeterHint_4),
        new(3, "3/4", Strings.MeterHint_3),
        new(0, Strings.Meter_Even, Strings.MeterHint_Even),
    ];

    public Choice SelectedMeter
    {
        get => _selectedMeter;
        set
        {
            if (value is null || !SetField(ref _selectedMeter, value)) return;
            if (IsMetronomeRunning && PhraseActive) _ = RestartPhraseAsync(_playingPhrase); // clicks inside the phrase change
            else SyncMetronome();
            // the bars in the tab strip follow 4/4 or 3/4, as the phrase follows the tempo; "Even" leaves them as they
            // are, and so does a song from a file (its own bars are the song's)
            if ((int)value.Value > 0 && _phrase.Bars is null && _phrase.BeatsPerBar != (int)value.Value)
                SetPhraseQuietly(_phrase.WithMeter((int)value.Value));
        }
    }

    private int MetronomeAccent => (int)SelectedMeter.Value;

    private void SetPhraseQuietly(Phrase phrase)
    {
        _phrase = phrase;
        OnPropertyChanged(nameof(Phrase));
        OnPropertyChanged(nameof(PhraseSteps));
        OnPropertyChanged(nameof(PhraseBeatsPerBar));
        OnPropertyChanged(nameof(PhraseBarStarts));
        OnPropertyChanged(nameof(PhraseMeters));
        OnPropertyChanged(nameof(PhraseTempos));
        OnPropertyChanged(nameof(SongPartMarks));
        OnPhraseInfoChanged();
        if (_mode == BuildMode.Phrase) Current = phrase;
    }

    public int PhraseBeatsPerBar => _phrase.BeatsPerBar;

    /// <summary>Where the bar lines go in the tab strip (own bars from a file, or every BeatsPerBar).</summary>
    public IReadOnlyList<double> PhraseBarStarts => _phrase.BarStarts(Math.Max(_phrase.Length, 1) + 4);

    /// <summary>The time signatures in the tab strip: where the song starts and wherever it changes.</summary>
    public IReadOnlyList<(double Start, int Numerator, int Denominator)> PhraseMeters
    {
        get
        {
            if (_phrase.Bars is not { Count: > 0 } bars) return [(0, _phrase.BeatsPerBar, 4)];
            var list = new List<(double, int, int)>();
            var t = 0.0;
            (int, int)? last = null;
            foreach (var b in bars)
            {
                if (last != (b.Numerator, b.Denominator)) list.Add((t, b.Numerator, b.Denominator));
                last = (b.Numerator, b.Denominator);
                t += b.Length;
            }
            return list;
        }
    }

    /// <summary>The tempo marks over the sheet: a song's tempo where it starts and wherever its bars change it (none for a phrase of one tempo).</summary>
    public IReadOnlyList<(double Start, int Bpm)> PhraseTempos
    {
        get
        {
            if (_phrase.Bars is not { Count: > 0 } bars) return [];
            var list = new List<(double, int)>();
            var t = 0.0;
            var last = -1;
            foreach (var b in bars)
            {
                var bpm = (int)Math.Round(_phrase.Tempo * b.TempoScale);
                if (bpm != last) list.Add((t, bpm));
                last = bpm;
                t += b.Length;
            }
            return list.Count > 1 ? list : [];
        }
    }

    /// <summary>Section names ("Intro", "Solo") and where they start.</summary>
    public IReadOnlyList<(double Start, string Name)> PhraseSections
    {
        get
        {
            if (_phrase.Bars is not { } bars) return [];
            var list = new List<(double, string)>();
            var t = 0.0;
            foreach (var b in bars) { if (b.Section is { } s) list.Add((t, s)); t += b.Length; }
            return list;
        }
    }

    public Phrase Phrase => _phrase;
    public IReadOnlyList<PhraseStep> PhraseSteps => _phrase.Steps;

    public int SelectedStep
    {
        get => _selectedStep;
        private set
        {
            if (!SetField(ref _selectedStep, value)) return;
            _selectedString = -1; // another step: all of its notes
            if (_selectionEnd >= 0) { _selectionEnd = -1; OnSelectionChanged(); }
            OnPropertyChanged(nameof(HasSelectedStep));
            OnPropertyChanged(nameof(CanCopySteps));
            OnTempoHereChanged();
            OnCurrentPartChanged();
        }
    }

    public bool HasSelectedStep => _selectedStep >= 0 && _selectedStep < _phrase.Steps.Count;

    public int PlayingStep
    {
        get => _playingStep;
        private set
        {
            if (value >= 0) _lastStep = value;
            if (!SetField(ref _playingStep, value)) return;
            if (value < 0) PlayingProgress = -1;
            OnTempoHereChanged();
            OnCurrentPartChanged();
        }
    }

    private double _playingProgress = -1;

    /// <summary>
    /// Where the sound is, counted in steps: 12.5 is halfway through step 12. The cursor on the sheet glides by it,
    /// as fast as the notes go (−1: nothing playing).
    /// </summary>
    public double PlayingProgress
    {
        get => _playingProgress;
        private set => SetField(ref _playingProgress, value);
    }

    // ---- Techniques on the selected step: bend / release / vibrato ----

    public IReadOnlyList<Choice> Bends { get; } =
    [
        new(0, Strings.Bend_None, Strings.BendHint_0),
        new(1, "½", Strings.BendHint_1),
        new(2, Strings.Bend_Full, Strings.BendHint_2),
        new(3, "1½", Strings.BendHint_3),
    ];

    /// <summary>The bends of the chosen notes that a finger holds (an open string can't be bent).</summary>
    private IReadOnlyList<Articulation> ChosenTechniques =>
        Exploring ? [_exploreTechnique]
        : [.. StyledNotes.Where(x => x.Note is { Fret: > 0 }).Select(x => x.Note!.Technique ?? new Articulation())];

    /// <summary>None chosen while the notes are bent differently.</summary>
    public Choice? SelectedBend
    {
        get => ChosenTechniques.Select(BendOf).Distinct().ToList() switch
        {
            [] => Bends[0],
            [var bend] => Bends.First(b => (int)b.Value == bend),
            _ => null,
        };
        set { if (value is not null) SetTechnique(t => Simple(t) with { BendSemitones = (int)value.Value }); }
    }

    public bool IsRelease
    {
        get => ChosenTechniques is { Count: > 0 } all && all.All(t => Simple(t).Release);
        set => SetTechnique(t => Simple(t) with { Release = value });
    }

    public bool IsVibrato
    {
        get => ChosenTechniques is { Count: > 0 } all && all.All(t => t.Vibrato);
        set => SetTechnique(t => t with { Vibrato = value });
    }

    /// <summary>A bend or a release is on the chosen notes (or they differ): the Bend button is lit.</summary>
    public bool HasBend => SelectedBend != Bends[0] || IsRelease;

    public bool CanUseTechnique => Exploring || HasSelectedStep && (IsMultiSelected || !_phrase.Steps[SelectedStep].Tied) && ChosenTechniques.Count > 0;

    /// <summary>The bend in the picker that is nearest to a bend drawn as a curve in a file.</summary>
    private static int BendOf(Articulation t) => t.Curve is { Count: > 0 } ? Math.Clamp((int)Math.Ceiling(t.MaxBend - 0.25), 0, 3) : t.BendSemitones;

    /// <summary>The same without a curve: what the picker changes must not be overruled by it.</summary>
    private static Articulation Simple(Articulation t) => t.Curve is { Count: > 0 } curve
        ? new Articulation(BendOf(t), curve[^1].Semitones < t.MaxBend - 0.25, t.Vibrato)
        : t;

    /// <summary>Changes the bend of the chosen notes and plays the step so you hear and see it.</summary>
    private void SetTechnique(Func<Articulation, Articulation> change)
    {
        if (Exploring)
        {
            _exploreTechnique = change(_exploreTechnique);
            OnBendChanged();
            return;
        }
        if (!CanUseTechnique || ChosenTechniques.All(t => change(t) == t)) return;
        if (IsMultiSelected)
        {
            ChangeSelectedSteps(s => s.WithNotes([.. s.Notes.Select(n => n.Fret > 0 ? n with { Technique = change(n.Technique ?? new Articulation()) } : n)]));
            return;
        }
        var step = _phrase.Steps[SelectedStep];
        step = step.WithNotes(step.Notes.Select(n => IsChosen(n) && n.Fret > 0 ? n with { Technique = change(n.Technique ?? new Articulation()) } : n).ToList());
        SetPhrase(_phrase.Replace(SelectedStep, step), SelectedStep);
        PreviewStep(_phrase.Steps[SelectedStep]);
    }

    private void OnBendChanged()
    {
        OnPropertyChanged(nameof(SelectedBend));
        OnPropertyChanged(nameof(HasBend));
        OnPropertyChanged(nameof(IsRelease));
        OnPropertyChanged(nameof(IsVibrato));
        OnPropertyChanged(nameof(CanUseTechnique));
    }

    private void PreviewStep(PhraseStep step)
    {
        if (step.IsRest || step.Tied) return;
        var seconds = Math.Max(0.8, step.Duration.ToMilliseconds((int)Bpm) / 1000.0);
        var held = step with { Tied = false, Duration = new NoteDuration(Math.Max(1, (int)Math.Round(seconds * Bpm / 60 * 16)), 64) }; // at least ~0.8 s to hear it (beats × 16 = 64ths)
        Sounding = SoundingString.Of(step, ++_pluckSerial, held.Duration.ToMilliseconds((int)Bpm) / 1000.0);
        // a note slid into is heard together with the one it comes from
        var from = SelectedStep > 0 && SelectedStep < _phrase.Steps.Count && ReferenceEquals(_phrase.Steps[SelectedStep], step) && IsSlideOn
            ? _phrase.Steps[SelectedStep - 1] with { Tied = false, Duration = NoteDuration.Quarter }
            : null;
        Play(new Phrase(from is null ? [held] : [from, held], (int)Bpm, _phrase.BeatsPerBar));
    }

    // ---- Playback speed ----

    private double _speedPercent = 100;

    /// <summary>Practice speed: 10 % (very slow) … 200 % (double), on top of the metronome tempo.</summary>
    public double SpeedPercent
    {
        get => _speedPercent;
        set
        {
            var v = Math.Clamp(Math.Round(value / 5) * 5, 10, 200);
            if (!SetField(ref _speedPercent, v)) return;
            OnPropertyChanged(nameof(SpeedText));
            if (_playingPhrase is not null && PhraseState != PlayState.Stopped)
                _ = RestartPhraseAsync(_playingPhrase.WithTempo(EffectiveTempo)); // same place, new speed
        }
    }

    public string SpeedText => $"{(int)Math.Round(EffectiveTempo * TempoScaleHere)} BPM     {SpeedPercent:0} %";

    /// <summary>
    /// The song's tempo where it is now (the playing step, else the selected one) relative to its first tempo:
    /// the shown BPM follows tempo changes instead of always showing the opening tempo.
    /// </summary>
    private double TempoScaleHere
    {
        get
        {
            if (_mode != BuildMode.Phrase || _phrase.Bars is not { Count: > 0 } || _phrase.IsEmpty) return 1;
            var step = PlayingStep >= 0 ? PlayingStep : SelectedStep;
            if (step < 0 || step >= _phrase.Steps.Count) return _phrase.TempoAt(0) / _phrase.Tempo;
            return _phrase.TempoAt(_phrase.StepStarts()[step] + 1e-9) / _phrase.Tempo;
        }
    }

    private double _shownTempoScale = 1;

    private void OnTempoHereChanged()
    {
        var scale = TempoScaleHere;
        if (Math.Abs(scale - _shownTempoScale) < 1e-9) return; // most steps: same tempo, nothing to redraw
        _shownTempoScale = scale;
        OnPropertyChanged(nameof(SpeedText));
        OnPropertyChanged(nameof(PhraseFacts)); OnPropertyChanged(nameof(TempoField)); OnPropertyChanged(nameof(PhraseMeterFacts));
        OnPropertyChanged(nameof(BpmText));
    }

    private int EffectiveTempo => Math.Clamp((int)Math.Round(Bpm * SpeedPercent / 100), 5, 600);

    // ---- Playing style of the selected step's notes ----

    /// <summary>Every chosen note is played like this.</summary>
    private bool AllNotes(Func<NoteStyle, bool> isSo) => StyledNotes.ToList() is { Count: > 0 } all && all.All(x => isSo(x.Style));

    public bool IsLetRing { get => AllNotes(s => s.LetRing); set => SetStyle(s => s with { LetRing = value }); }
    public bool IsPalmMute { get => AllNotes(s => s.PalmMute); set => SetStyle(s => s with { PalmMute = value }); }
    public bool IsDead
    {
        get => AllNotes(s => s.Dead);
        // a click without pitch: there is nothing to slide to or to hammer on
        set => SetStyle(s => value ? s with { Dead = true, Legato = false, SlideFrom = 0, SlideOut = 0, Harmonic = HarmonicKind.None, HarmonicShift = 0 } : s with { Dead = false });
    }
    public bool IsStaccato { get => AllNotes(s => s.Staccato); set => SetStyle(s => s with { Staccato = value, LetRing = !value && s.LetRing }); }
    public bool IsAccent { get => AllNotes(s => s.Accent > 0); set => SetStyle(s => s with { Accent = value ? 1 : 0 }); }
    public bool IsGhost { get => AllNotes(s => s.Accent < 0); set => SetStyle(s => s with { Accent = value ? -1 : 0 }); }

    /// <summary>Notes to style: not a rest, and not a tie (a tie only holds the previous step's notes).</summary>
    public bool CanStyle => Exploring || IsMultiSelected ? Exploring || StylableSteps.Any()
        : HasSelectedStep && !_phrase.Steps[SelectedStep].IsRest && !_phrase.Steps[SelectedStep].Tied;

    /// <summary>Changes how the chosen notes of the selected step are played, then plays the step.</summary>
    /// <summary>A style that suits any note: on all the selected steps at once.</summary>
    private void SetStyle(Func<NoteStyle, NoteStyle> change)
    {
        if (!Exploring && IsMultiSelected)
        {
            ChangeSelectedSteps(s => s.WithNotes([.. s.Notes.Select(n => n with { Style = Plain(change(n.Style ?? new NoteStyle())) })]));
            return;
        }
        SetStyle((_, style) => change(style));
    }

    private static NoteStyle? Plain(NoteStyle style) => style == new NoteStyle() ? null : style;

    /// <summary>A style that depends on the note (its fret, the note before): one step only.</summary>
    private void SetStyle(Func<VoicingNote?, NoteStyle, NoteStyle> change)
    {
        if (Exploring) { _exploreStyle = change(null, _exploreStyle); OnStyleChanged(); return; } // only for the notes you try out
        if (!CanStyle || IsMultiSelected) return;
        var step = _phrase.Steps[SelectedStep];
        step = step.WithNotes(step.Notes.Select(n => IsChosen(n) ? n with { Style = change(n, n.Style ?? new NoteStyle()) } : n).ToList());
        SetPhrase(_phrase.Replace(SelectedStep, step), SelectedStep);
        PreviewStep(_phrase.Steps[SelectedStep]);
    }

    private void OnStyleChanged()
    {
        foreach (var name in new[] { nameof(IsLetRing), nameof(IsPalmMute), nameof(IsDead), nameof(IsStaccato), nameof(IsHammerOn), nameof(IsPullOff), nameof(CanHammerOn), nameof(CanPullOff), nameof(IsAccent), nameof(IsGhost), nameof(CanStyle), nameof(CanStyleOne),
            nameof(HasSlide), nameof(IsSlideOn), nameof(IsSlideRepicked), nameof(IsSlideFromBelow), nameof(IsSlideFromAbove), nameof(IsSlideDown), nameof(IsSlideUp), nameof(CanSlideOn), nameof(CanSlide),
            nameof(HasHarmonic), nameof(CanNaturalHarmonic), nameof(IsNaturalHarmonic), nameof(IsArtificialHarmonic), nameof(IsPinchHarmonic), nameof(IsSemiHarmonic), nameof(IsTapHarmonic),
            nameof(CanChooseHarmonicHeight), nameof(SelectedHarmonicHeight) })
            OnPropertyChanged(name);
        OnFingeringChanged();
    }

    public ICommand AddStepCommand { get; private set; } = null!;
    public ICommand DeleteStepCommand { get; private set; } = null!;
    public ICommand ClearPhraseCommand { get; private set; } = null!;
    public ICommand SelectStepCommand { get; private set; } = null!;

    private void SetPhrase(Phrase phrase, int selectedStep)
    {
        if (!ReferenceEquals(phrase, _phrase) && !_restoringHistory)
        {
            _undo.Push((_phrase, SelectedStep));
            if (_undo.Count > MaxHistory) _undo = new Stack<(Phrase, int)>(_undo.Take(MaxHistory).Reverse());
            _redo.Clear();
            OnHistoryChanged();
        }
        var wasMulti = IsMultiSelected;
        if (phrase.Steps.Count != _phrase.Steps.Count) { ClearRange(); _selectionEnd = -1; } // steps moved: the range would point elsewhere
        // A paused sound belongs to the old phrase: after any change, ▶ must start the new one fresh
        // (otherwise "resume" would play notes that are no longer there).
        if (!ReferenceEquals(phrase, _phrase) && PhraseState == PlayState.Paused) StopPhrase();
        _phrase = phrase;
        _applying = true;
        try
        {
            ModeIndex = (int)BuildMode.Phrase;
        }
        finally
        {
            _applying = false;
        }
        SelectedStep = Math.Clamp(selectedStep, -1, phrase.Steps.Count - 1);
        _lastStep = SelectedStep;
        if (!HasSelectedStep || phrase.Steps[SelectedStep].Notes.All(n => n.StringIndex != _selectedString)) _selectedString = -1; // taken off
        _playFromHere = false;
        OnPropertyChanged(nameof(Phrase));
        OnPropertyChanged(nameof(PhraseSteps));
        OnPropertyChanged(nameof(PhraseBeatsPerBar));
        OnPropertyChanged(nameof(PhraseBarStarts));
        OnPropertyChanged(nameof(PhraseSections));
        OnPropertyChanged(nameof(SongParts));
        OnPropertyChanged(nameof(HasSongParts));
        OnPropertyChanged(nameof(SongPartMarks));
        _shownPart = null;
        OnCurrentPartChanged();
        OnPhraseInfoChanged();
        OnPropertyChanged(nameof(IsTied));
        OnPropertyChanged(nameof(CanTie));
        OnTechniqueChanged();
        if (wasMulti != IsMultiSelected) OnSelectionChanged();
        Current = phrase;
        _shownTempoScale = double.NaN; // another phrase: show its tempo here afresh
        OnTempoHereChanged();
    }

    /// <summary>Adds an empty step (a rest until you click notes into it) after the selected one.</summary>
    private void AddStep()
    {
        if (_mode != BuildMode.Phrase || Exploring || _isTechnique) return;
        var at = HasSelectedStep ? SelectedStep + 1 : _phrase.Steps.Count;
        SetPhrase(_phrase.Insert(at, PhraseStep.Rest(CurrentDuration)), at);
    }

    private void DeleteStep()
    {
        if (!HasSelectedStep || Exploring) return;
        if (IsMultiSelected)
        {
            var (first, last) = (SelectionFirst, SelectionLast);
            var phrase = _phrase;
            for (var i = last; i >= first; i--) phrase = phrase.RemoveAt(i);
            SetPhrase(phrase, first - 1 >= 0 ? first - 1 : 0);
            return;
        }
        SetPhrase(_phrase.RemoveAt(SelectedStep), SelectedStep - 1 >= 0 ? SelectedStep - 1 : 0);
    }

    private void SelectStep(object? p)
    {
        if (p is not int index || index < 0 || index >= _phrase.Steps.Count) return;
        var outsideRange = HasRange && (index < RangeStart || index > RangeEnd);
        if (outsideRange) ClearRange();
        ClearSelection(); // a click: one step again
        SelectedStep = _lastStep = index;
        _selectedString = -1;
        _playFromHere = true;
        if (PhraseState != PlayState.Stopped && _playingPhrase is not null)
        {
            if (outsideRange)
            {
                // the loop was a part of the phrase: carry on with the whole phrase from the clicked step
                var wasPlaying = PhraseState == PlayState.Playing;
                StopPhrase();
                SelectedStep = index;
                if (wasPlaying) TogglePhrasePlayback(_phrase);
            }
            else
            {
                _sound?.SeekPhrase(StepStart(_playingPhrase, index - _playOffset)); // click in the tab strip = jump there
                PlayingStep = -1;
            }
        }
        // show the step's duration in the picker without changing anything
        var d = _phrase.Steps[index].Duration;
        _selectedDuration = Durations.FirstOrDefault(c => (NoteDuration)c.Value == d.Base) ?? _selectedDuration;
        _isDotted = d.IsDotted;
        _isTriplet = d.IsTriplet;
        OnPropertyChanged(nameof(SelectedDuration));
        OnPropertyChanged(nameof(IsDotted));
        OnPropertyChanged(nameof(IsTriplet));
        OnPropertyChanged(nameof(IsTied));
        OnPropertyChanged(nameof(CanTie));
        OnTechniqueChanged();
        Refresh();
    }

    private void OnTechniqueChanged()
    {
        OnNoteTargetsChanged();
        OnStyleChanged();
        OnBendChanged();
    }

    private void ApplyDurationToSelectedStep()
    {
        if (_mode != BuildMode.Phrase || !HasSelectedStep || Exploring) return;
        if (IsMultiSelected)
        {
            var phrase = _phrase;
            foreach (var i in SelectedSteps) if (phrase.Steps[i].Duration != CurrentDuration) phrase = phrase.Replace(i, phrase.Steps[i] with { Duration = CurrentDuration });
            if (!ReferenceEquals(phrase, _phrase)) SetPhrase(phrase, SelectedStep);
            return;
        }
        var step = _phrase.Steps[SelectedStep];
        if (step.Duration == CurrentDuration) return;
        SetPhrase(_phrase.Replace(SelectedStep, step with { Duration = CurrentDuration }), SelectedStep);
    }

    /// <summary>A click on the neck in phrase mode: put the note into the selected step (a new one if there is none).</summary>
    private bool ToggleInPhrase(int stringIndex, int fret)
    {
        var phrase = _phrase;
        var index = SelectedStep;
        if (!HasSelectedStep)
        {
            index = phrase.Steps.Count;
            phrase = phrase.Insert(index, PhraseStep.Rest(CurrentDuration));
        }
        var step = phrase.Steps[index] with { Tied = false }; // editing notes breaks a tie
        step = step.Toggle(Board, stringIndex, fret);
        SetPhrase(phrase.Replace(index, step), index);
        return step.Notes.Any(n => n.StringIndex == stringIndex && n.Fret == fret);
    }

    /// <summary>Moves the highlight along the phrase while it plays.</summary>
    public enum PlayState { Stopped, Playing, Paused }

    private PlayState _phraseState = PlayState.Stopped;
    private bool _isLooping;
    private Phrase? _playingPhrase;
    private System.Diagnostics.Stopwatch? _fallbackClock;

    /// <summary>Phrase playback: ▶ starts, ❚❚ pauses, ▶ again continues from the same place.</summary>
    public PlayState PhraseState
    {
        get => _phraseState;
        private set
        {
            if (!SetField(ref _phraseState, value)) return;
            OnPropertyChanged(nameof(PlayButtonText));
            if (value != PlayState.Playing || _hasPlayed) return;
            _hasPlayed = true;
            OnPropertyChanged(nameof(InvitesToPlay));
        }
    }

    public string PlayButtonText => IsPhraseMode && PhraseState == PlayState.Playing ? "❚❚" : !IsPhraseMode && _arpeggioPlaying ? "■" : "▶";

    /// <summary>
    /// Loop, as in Songsterr: switching it on puts a loop over the bar being played (or selected); both its edges
    /// can then be dragged in the tab strip, down to a single step. Switching it off plays the whole phrase again.
    /// </summary>
    public bool IsLooping
    {
        get => _isLooping;
        set
        {
            if (!SetField(ref _isLooping, value)) return;
            if (!value) IsSpeedTrainer = false; // nothing to go round any more
            // steps selected: exactly them; a short phrase, made from scratch most likely: all of it goes round, not just the bar where the cursor is
            if (value && IsMultiSelected)
                SetRange(SelectionFirst, SelectionLast);
            else if (value && !HasRange && _phrase.BarCount < WholeLoopBars)
                _ = RestartPhraseAsync(_playingPhrase);
            else if (value && !_phrase.IsEmpty && LoopBar(CurrentStepForLoop()) is var (first, last))
                SetRange(first, last);
            else if (!value && HasRange)
                SetRange(-1, -1);
            else
                _ = RestartPhraseAsync(_playingPhrase); // re-render with or without the tail folded back, same spot
        }
    }

    /// <summary>A phrase shorter than this loops whole; a longer one loops the bar where it is.</summary>
    private const int WholeLoopBars = 5;

    /// <summary>Where playback is, or the selected step when stopped.</summary>
    private int CurrentStepForLoop() =>
        PlayingStep >= 0 ? PlayingStep : HasSelectedStep ? SelectedStep : 0;

    /// <summary>The first and last step of the bar a step is in.</summary>
    private (int First, int Last)? LoopBar(int step)
    {
        if (step < 0 || step >= _phrase.Steps.Count) return null;
        var starts = _phrase.StepStarts();
        var bars = _phrase.BarStarts(_phrase.Length + 1);
        var barStart = bars.LastOrDefault(b => b <= starts[step] + 1e-9);
        var barEnd = bars.FirstOrDefault(b => b > barStart + 1e-9, double.MaxValue);
        var first = Enumerable.Range(0, _phrase.Steps.Count).First(i => starts[i] >= barStart - 1e-9);
        var last = Enumerable.Range(0, _phrase.Steps.Count).Last(i => starts[i] < barEnd - 1e-9);
        return (Math.Min(first, step), Math.Max(last, step));
    }

    /// <summary>Dragging an edge of the loop in the tab strip: the new first and last step.</summary>
    public ICommand SetLoopCommand => _setLoopCommand ??= new RelayCommand(p =>
    {
        if (p is not ValueTuple<int, int> (var first, var last) || first < 0 || last < first || last >= _phrase.Steps.Count) return;
        if (first == RangeStart && last == RangeEnd) return;
        if (!_isLooping) { _isLooping = true; OnPropertyChanged(nameof(IsLooping)); }
        SetRange(first, last);
    });

    private ICommand? _setLoopCommand;

    /// <summary>A new loop (or none): playback carries on from where it is, inside the new loop.</summary>
    private void SetRange(int first, int last)
    {
        var at = CurrentStepForLoop();
        (_rangeStart, _rangeEnd) = (first, last);
        OnRangeChanged();
        if (PhraseState == PlayState.Stopped) return;
        var wasPlaying = PhraseState == PlayState.Playing;
        StopPhrase();
        SelectedStep = HasRange && (at < first || at > last) ? first : at;
        _playFromHere = true;
        if (wasPlaying) TogglePhrasePlayback(_phrase);
    }

    /// <summary>
    /// Re-renders the phrase that is playing (new tone, loop on/off, another track) and carries on
    /// from the same place — paused stays paused.
    /// </summary>
    private async Task RestartPhraseAsync(Phrase? phrase)
    {
        if (phrase is null || _sound is null || PhraseState == PlayState.Stopped) return;
        var paused = PhraseState == PlayState.Paused;
        _playingPhrase = phrase;
        try
        {
            SyncBand();
            await _sound.ChangePhraseAsync(phrase, IsLooping, paused, PhraseClicks);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Phrase playback failed", ex);
            Status = Strings.Error_Sound;
            return;
        }
        StartPhraseCursor();
        if (paused) _cursorTimer?.Stop();
    }

    /// <summary>Where a step starts, in whole notes.</summary>
    private double StepStart(Phrase phrase, int index) =>
        index <= 0 ? 0 : phrase.Steps.Take(index).Sum(s => s.Duration.Value);

    public ICommand StopPhraseCommand { get; private set; } = null!;

    /// <summary>
    /// The step was chosen by hand, not left selected by an edit. After writing the last step ▶ plays the whole phrase
    /// from the start: that step alone is never what you want to hear.
    /// </summary>
    private bool _playFromHere;

    private void TogglePhrasePlayback(Phrase phrase)
    {
        switch (PhraseState)
        {
            case PlayState.Playing:
                _sound?.PausePhrase();
                _fallbackClock?.Stop();
                _cursorTimer?.Stop();
                PhraseState = PlayState.Paused;
                return;
            case PlayState.Paused when _playingPhrase is not null:
                _sound?.ResumePhrase();
                _fallbackClock?.Start();
                _cursorTimer?.Start();
                PhraseState = PlayState.Playing;
                return;
        }

        if (phrase.IsEmpty) return;
        // a loop plays on its own; otherwise the whole phrase
        _playOffset = HasRange ? RangeStart : 0;
        var part = HasRange ? phrase.Range(RangeStart, RangeEnd) : phrase;
        _playingPhrase = part.WithTempo(EffectiveTempo); // the metronome's tempo × speed
        PhraseState = PlayState.Playing;
        var from = HasRange && (SelectedStep < RangeStart || SelectedStep > RangeEnd) ? 0 : Math.Max(0, SelectedStep - _playOffset);
        if (!_playFromHere && part.Steps.Skip(from + 1).All(s => s.IsRest)) from = 0;
        _ = StartPhraseAsync(_playingPhrase, StepStart(_playingPhrase, from), countIn: IsCountIn && IsSynthesised); // from the selected step
    }

    private async Task StartPhraseAsync(Phrase phrase, double startWhole, bool countIn = false)
    {
        if (_sound is null) return;
        countIn &= _sound.IsLowLatency;  // the fallback player can't hold the phrase until the clicks end
        var slowStart = phrase.Length > 8 && !_sound.IsLowLatency; // the system player renders a whole song first
        if (slowStart) Status = Strings.Status_Preparing;
        try
        {
            // with a count-in the phrase is rendered first and waits paused, so the clicks and the first note line up
            _metronome?.Stop(); // from now on the clicks come with the phrase
            SyncBand();
            await _sound.PlayPhraseAsync(phrase, IsLooping, startWhole, paused: countIn, clicks: PhraseClicks);
            if (countIn && ReferenceEquals(phrase, _playingPhrase) && PhraseState == PlayState.Playing)
            {
                if (slowStart) Status = Strings.Status_Ready;
                await _sound.PlayCountInAsync(phrase.TempoAt(startWhole), CountInBeats(phrase));
                if (!ReferenceEquals(phrase, _playingPhrase) || PhraseState != PlayState.Playing) return; // stopped meanwhile
                _sound.ResumePhrase();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Phrase playback failed", ex);
            Status = Strings.Error_Sound;
            PhraseState = PlayState.Stopped;
            return;
        }
        if (!ReferenceEquals(phrase, _playingPhrase)) return;           // something else started meanwhile
        if (PhraseState == PlayState.Stopped) { _sound.StopPhrase(); return; }
        if (PhraseState == PlayState.Paused) { _sound.PausePhrase(); return; }
        if (slowStart && !countIn) Status = Strings.Status_Ready;
        Logger.Info($"Playing phrase: {phrase.Steps.Count} steps at {phrase.Tempo} BPM{(IsLooping ? ", looped" : "")}");
        StartPhraseCursor();
    }

    private void StopPhrase()
    {
        _sound?.StopPhrase();
        _cursorTimer?.Stop();
        _playingPhrase = null;
        _playOffset = 0;
        SyncMetronome(); // back to the free-running metronome if it is on
        PhraseState = PlayState.Stopped;
        PlayingStep = -1;
        Refresh();
    }

    /// <summary>Moves the highlight along the phrase, following the sound card's clock (so light and sound stay together).</summary>
    private void StartPhraseCursor()
    {
        if (_sound is null || _playingPhrase is null) return; // silent mode: nothing to follow
        if (Avalonia.Application.Current is null) return;     // no UI (unit tests): no timer to drive
        var phrase = _playingPhrase;
        var starts = phrase.StepStarts();
        // in the browser the same thread draws everything: looked at as often as a phone's screen shows it
        var interval = TimeSpan.FromMilliseconds(OperatingSystem.IsBrowser() ? 20 : 10);
        _fallbackClock = _sound.IsLowLatency ? null : System.Diagnostics.Stopwatch.StartNew();
        _cursorTimer?.Stop();
        var lastPosition = 0.0;
        _cursorTimer = new Avalonia.Threading.DispatcherTimer { Interval = interval };
        _cursorTimer.Tick += (_, _) =>
        {
            double position;
            if (_fallbackClock is null)
            {
                if (!_sound.IsPhrasePlaying && !_sound.IsPhrasePaused) { StopPhrase(); return; } // reached the end
                position = _sound.PictureWhole ?? 0;
            }
            else
            {
                position = phrase.WholeAt(_fallbackClock.Elapsed.TotalSeconds);
                if (position >= phrase.Length)
                {
                    if (!IsLooping) { StopPhrase(); return; }
                    position %= phrase.Length;
                }
            }

            var index = phrase.StepAt(position + 1e-9);
            if (index >= 0)
            {
                var length = phrase.Steps[index].Duration.Value;
                PlayingProgress = index + _playOffset + (length > 0 ? Math.Clamp((position - starts[index]) / length, 0, 0.999) : 0);
            }
            var wrapped = position < lastPosition - 1e-6;
            var again = wrapped && PlayingStep == _playOffset; // a loop of one step starts over
            if (wrapped) OnLoopPassed();
            lastPosition = position;
            if (index < 0 || index + _playOffset == PlayingStep && !again) return;
            PlayingStep = index + _playOffset;
            RevealFrets(phrase.Steps.Skip(index).Take(FretsLookAhead));
            var step = phrase.Steps[index];
            if (step.Notes.Count > 0 && !step.Tied) // a tie keeps ringing, no new pluck
                Sounding = SoundingString.Of(step, ++_pluckSerial, phrase.SecondsAt(starts[index] + step.Duration.Value) - phrase.SecondsAt(starts[index]));
            // only the dots follow the playing step; the names, the notes and the shapes of the phrase stay as they are
            if (Current is Phrase shown) ShowPhraseDots(shown);
            else Refresh();
        };
        _cursorTimer.Start();
    }

    // ---- Practising: a range of steps (A–B), count-in ----

    private int _rangeStart = -1, _rangeEnd = -1;
    private int _playOffset;   // index of the playing part's first step in the whole phrase
    private bool _isCountIn;

    /// <summary>First and last step of the loop; −1 = none.</summary>
    public int RangeStart => _rangeStart;
    public int RangeEnd => _rangeEnd;
    public bool HasRange => _rangeStart >= 0 && _rangeEnd >= _rangeStart && _rangeEnd < _phrase.Steps.Count;

    private void ClearRange()
    {
        if (_rangeStart < 0 && _rangeEnd < 0) return;
        (_rangeStart, _rangeEnd) = (-1, -1);
        OnRangeChanged();
        if (_isLooping) { _isLooping = false; OnPropertyChanged(nameof(IsLooping)); IsSpeedTrainer = false; } // the loop was that range
    }

    private void OnRangeChanged()
    {
        OnPropertyChanged(nameof(RangeStart));
        OnPropertyChanged(nameof(RangeEnd));
        OnPropertyChanged(nameof(HasRange));
        OnPropertyChanged(nameof(CanCopySteps));
    }

    /// <summary>One bar of clicks before the phrase starts (not when continuing after a pause).</summary>
    public bool IsCountIn
    {
        get => _isCountIn;
        set => SetField(ref _isCountIn, value);
    }

    private int CountInBeats(Phrase phrase) => MetronomeAccent > 0 ? MetronomeAccent : Math.Max(2, phrase.BeatsPerBar);

    // ---- Undo / redo of phrase edits (⌘Z / ⇧⌘Z) ----

    private const int MaxHistory = 200;
    private Stack<(Phrase Phrase, int Selected)> _undo = new();
    private readonly Stack<(Phrase Phrase, int Selected)> _redo = new();
    private bool _restoringHistory;

    public ICommand UndoCommand { get; private set; } = null!;
    public ICommand RedoCommand { get; private set; } = null!;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    private void Undo() => Restore(_undo, _redo);
    private void Redo() => Restore(_redo, _undo);

    private void Restore(Stack<(Phrase Phrase, int Selected)> from, Stack<(Phrase Phrase, int Selected)> to)
    {
        if (_mode != BuildMode.Phrase || from.Count == 0 || _isTechnique) return;
        var (phrase, selected) = from.Pop();
        to.Push((_phrase, SelectedStep));
        if (PhraseState != PlayState.Stopped) StopPhrase();
        _restoringHistory = true;
        try { SetPhrase(phrase, selected); }
        finally { _restoringHistory = false; }
        OnHistoryChanged();
    }

    /// <summary>A song or a saved phrase was opened: its edits start from scratch.</summary>
    private void ResetPhraseHistory()
    {
        _undo.Clear();
        _redo.Clear();
        OnHistoryChanged();
    }

    private void OnHistoryChanged()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    // ---- Voicings (several notes at once) ----

    public ICommand ClearVoicingCommand { get; private set; } = null!;
    public ICommand EditAsVoicingCommand { get; private set; } = null!;

    /// <summary>Any chord can be turned into an editable voicing: the shape picked, or the one ▶ plays.</summary>
    public bool CanEditAsVoicing => IsChordMode;

    private void SetVoicing(Voicing voicing)
    {
        _voicing = _builtVoicing = voicing;
        _applying = true;
        try
        {
            if (!voicing.IsEmpty) Root = voicing.Tonic; // no rebuild while applying
            ModeIndex = (int)BuildMode.Voicing;
        }
        finally
        {
            _applying = false;
        }
        OnPropertyChanged(nameof(IsRootPickerActive));
        OnPropertyChanged(nameof(RootPickerOpacity));
        Current = voicing;
    }

    private void EditAsVoicing()
    {
        if (Current is not Chord chord) return;
        var voicing = IsolateShape && SelectedShape?.Shape is RootWindowShape shape
            ? Voicing.FromShape(Board, chord, shape)
            : new Voicing(NeckRoute.For(Board, chord, ShownPositions()).Steps.SelectMany(s => s.Notes).ToList());
        if (voicing.IsEmpty) return;
        SetVoicing(voicing);
        Status = string.Format(Strings.Status_VoicingFromShape, chord.Name);
    }

    // ---- Dot colours ----

    public ObservableCollection<ColorSlotViewModel> ColorSlots { get; }
    public IReadOnlyList<PaletteColor> Palette { get; }

    /// <summary>Colours by degree (index 0 = degree 1), for the fretboard.</summary>
    public IReadOnlyList<Color> DotColors
    {
        get => _dotColors;
        private set => SetField(ref _dotColors, value);
    }

    private void UpdateDotColors() => DotColors = ColorSlots.OrderBy(s => s.Degree).Select(s => s.Color).ToList();

    // ---- Tone ----

    public IReadOnlyList<Choice> Tones { get; } =
        Instrument.Available.Select(i => new Choice(i, i.Name, i.Description)).ToList();

    private Choice? _selectedTone;

    /// <summary>The guitar tone; choosing one plays a short E chord so you can hear it.</summary>
    public Choice SelectedTone
    {
        get => _selectedTone ??= Tones[0];
        set
        {
            if (value is null || !SetField(ref _selectedTone, value)) return;
            if (!_loadingPreferences) _ownTone = null; // chosen by hand: this is the user's own now
            if (_sound is null) return;
            _sound.Instrument = (Instrument)value.Value;
            if (PhraseState != PlayState.Stopped) _ = RestartPhraseAsync(_playingPhrase); // the song carries on in the new tone
            else if (!_loadingPreferences) Play(new Chord(4, ChordQuality.Major)); // not when restoring last time's tone
            Logger.Info($"Tone: {value.Label}");
        }
    }

    // ---- Metronome ----

    public ICommand ToggleMetronomeCommand { get; }

    public double Bpm
    {
        get => _bpm;
        set
        {
            var bpm = Math.Clamp(Math.Round(value), ClickTrackRenderer.MinBpm, ClickTrackRenderer.MaxBpm);
            if (!SetField(ref _bpm, bpm)) return;
            OnPropertyChanged(nameof(BpmText));
            OnPropertyChanged(nameof(PhraseFacts)); OnPropertyChanged(nameof(TempoField)); OnPropertyChanged(nameof(PhraseMeterFacts));
            OnPropertyChanged(nameof(SpeedText));
            SyncMetronome(); // change tempo on the fly
        }
    }

    public string BpmText => string.Format(Strings.Metronome_Bpm, (int)Math.Round(_bpm * TempoScaleHere));

    public bool IsMetronomeRunning
    {
        get => _isMetronomeRunning;
        private set { if (SetField(ref _isMetronomeRunning, value)) OnPropertyChanged(nameof(MetronomeButtonText)); }
    }

    public string MetronomeButtonText => IsMetronomeRunning ? "❚❚" : "▶";

    private void ToggleMetronome()
    {
        try
        {
            IsMetronomeRunning = !IsMetronomeRunning;
            if (PhraseActive) _ = RestartPhraseAsync(_playingPhrase); // the clicks live inside the phrase's sound
            else SyncMetronome();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Metronome failed", ex);
            Status = Strings.Error_Sound;
        }
    }

    /// <summary>A phrase is playing or paused (its sound carries the metronome clicks, in time with the music).</summary>
    private bool PhraseActive => PhraseState != PlayState.Stopped && _playingPhrase is not null;

    /// <summary>Clicks to mix into the phrase: none, even, or with the first beat of every bar accented.</summary>
    private bool? PhraseClicks => IsMetronomeRunning ? MetronomeAccent > 0 : null;

    /// <summary>
    /// The free-running metronome only ticks while no phrase plays; during playback the clicks are rendered into the
    /// phrase so they follow its bars, tempo changes and time signatures.
    /// </summary>
    private void SyncMetronome()
    {
        if (_metronome is null) return;
        if (IsMetronomeRunning && !PhraseActive) _metronome.Start((int)Bpm, MetronomeAccent);
        else _metronome.Stop();
    }

    /// <summary>
    /// The notes of an isolated shape. A chord around its root (6th…3rd string) is shown as a chord you can play —
    /// one note per string, picked the way "Edit as voicing" picks them — not as every chord tone in the area.
    /// </summary>
    private IReadOnlyList<FretPosition> ShapePositions(FretboardShape shape)
    {
        var positions = shape.Positions(Board, Current);
        if (Current is not Chord chord || shape is not RootWindowShape) return positions;
        var playable = Voicing.FromShape(Board, chord, shape).Notes.Select(n => (n.StringIndex, n.Fret)).ToHashSet();
        return positions.Where(p => playable.Contains((p.StringIndex, p.Fret))).ToList();
    }

    // ---- Isolated shapes ----

    /// <summary>Show one shape (a 3NPS pattern, a pentatonic box, the area around one root) instead of the whole neck.</summary>
    public bool IsolateShape
    {
        get => _isolateByMode.GetValueOrDefault(_mode);
        set
        {
            if (value == IsolateShape) return;
            _isolateByMode[_mode] = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsShapePickerVisible));
            OnPropertyChanged(nameof(CanEditAsVoicing));
            Refresh();
            UpdateArpeggio();
        }
    }

    /// <summary>The Whole neck / Isolate shape switch.</summary>
    public ICommand SetIsolateShapeCommand => _setIsolateShapeCommand ??= new RelayCommand(p => { if (p is bool on) IsolateShape = on; });
    private ICommand? _setIsolateShapeCommand;

    /// <summary>Shapes available for the current construction.</summary>
    public IReadOnlyList<ShapeChoice> ShapeOptions
    {
        get => _shapeOptions;
        private set => SetField(ref _shapeOptions, value);
    }

    public ShapeChoice? SelectedShape
    {
        get => _selectedShape;
        set
        {
            if (value is null || !SetField(ref _selectedShape, value)) return;
            OnPropertyChanged(nameof(CanEditAsVoicing));
            Refresh();
            UpdateArpeggio();
        }
    }

    public string ShapeTitle
    {
        get => _shapeTitle;
        private set => SetField(ref _shapeTitle, value);
    }

    public bool IsShapePickerVisible => IsolateShape && ShapeOptions.Count > 1; // one shape (a note): nothing to pick

    /// <summary>Rebuilds the shape list when the kind of construction changes, keeping the chosen position if it still exists.</summary>
    private void UpdateShapeOptions()
    {
        var shapes = ShapeCatalog.For(Current);
        var title = ShapeCatalog.Title(Current);
        var sameKind = title == ShapeTitle && shapes.Count == ShapeOptions.Count &&
                       shapes.Select(s => s.GetType()).SequenceEqual(ShapeOptions.Select(o => o.Shape.GetType()));
        if (sameKind) return;

        var index = _selectedShape is null ? 0 : Math.Max(0, ShapeOptions.ToList().IndexOf(_selectedShape));
        ShapeTitle = title;
        ShapeOptions = shapes.Select(s => new ShapeChoice(s)).ToList();
        _selectedShape = ShapeOptions.Count == 0 ? null : ShapeOptions[Math.Min(index, ShapeOptions.Count - 1)];
        OnPropertyChanged(nameof(SelectedShape));
        OnPropertyChanged(nameof(IsShapePickerVisible));
    }

    public const int MinVisibleFrets = 15;

    /// <summary>How many frets the neck shows (15–24). A double because it is bound to a slider.</summary>
    public double VisibleFrets
    {
        get => _visibleFrets;
        set
        {
            var frets = Math.Clamp(Math.Round(value), MinVisibleFrets, Board.FretCount);
            _chosenFrets = frets;
            if (SetField(ref _visibleFrets, frets)) OnPropertyChanged(nameof(VisibleFretsText));
        }
    }

    private double _chosenFrets; // the user's own choice: what is remembered between runs
    private const int FretsLookAhead = 4;

    /// <summary>A note being played (or coming right up) beyond the shown part of the neck: the neck shows more frets.</summary>
    public void RevealFrets(IEnumerable<PhraseStep> steps)
    {
        var highest = steps.SelectMany(s => s.Notes).Select(n => n.Fret).DefaultIfEmpty(0).Max();
        if (highest <= _visibleFrets) return;
        var chosen = _chosenFrets;
        VisibleFrets = highest;
        _chosenFrets = chosen;
    }

    public string VisibleFretsText => string.Format(Strings.Settings_FretsValue, (int)_visibleFrets);

    /// <summary>The string that was just plucked; the fretboard lights up its sounding length.</summary>
    public SoundingString? Sounding
    {
        get => _sounding;
        private set => SetField(ref _sounding, value);
    }

    public Choice SelectedQuality
    {
        get => _selectedQuality;
        set
        {
            if (value is null || !SetField(ref _selectedQuality, value)) return;
            // a power chord takes no extensions: clear them instead of refusing the click
            if ((ChordQuality)value.Value == ChordQuality.Power)
                foreach (var chip in Extensions) chip.Reset(false);
            Rebuild();
        }
    }

    /// <summary>The quick pick that matches the current chord (null when the chord isn't one of them).</summary>
    public Choice? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedPreset)) return; // the list clears itself when nothing matches
            var preset = (ChordPreset)value.Value;
            _applying = true;
            try
            {
                SelectedQuality = ChordQualities.First(c => (ChordQuality)c.Value == preset.Quality);
                foreach (var chip in Extensions) chip.Reset(preset.Extensions.Contains(chip.Extension));
            }
            finally { _applying = false; }
            Rebuild();
        }
    }

    private void SyncPreset()
    {
        var match = Current is Chord chord ? ChordPresets.FirstOrDefault(c => ((ChordPreset)c.Value).Matches(chord)) : null;
        if (ReferenceEquals(match, _selectedPreset)) return;
        _selectedPreset = match;
        OnPropertyChanged(nameof(SelectedPreset));
    }

    public Choice SelectedScaleFamily
    {
        get => _selectedScaleFamily;
        set
        {
            if (value is null || !SetField(ref _selectedScaleFamily, value)) return;
            OnPropertyChanged(nameof(ScaleTypesInFamily));
            // picking a family shows its first scale right away
            if (((ScaleType)_selectedScale.Value).Family() != (ScaleFamily)value.Value)
                SelectedScale = ScaleTypesInFamily[0];
            else
                OnPropertyChanged(nameof(SelectedScale)); // the list was rebuilt: select it again
        }
    }

    public Choice SelectedScale
    {
        get => _selectedScale;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedScale)) return;
            _selectedScale = value;
            var family = ScaleFamilies.First(c => (ScaleFamily)c.Value == ((ScaleType)value.Value).Family());
            if (!ReferenceEquals(family, _selectedScaleFamily))
            {
                _selectedScaleFamily = family;
                OnPropertyChanged(nameof(SelectedScaleFamily));
                OnPropertyChanged(nameof(ScaleTypesInFamily));
            }
            OnPropertyChanged();
            Rebuild();
        }
    }

    public Choice SelectedInterval
    {
        get => _selectedInterval;
        set { if (value is not null && SetField(ref _selectedInterval, value)) Rebuild(); }
    }

    public bool ShowDegrees
    {
        get => _showDegrees;
        set { if (SetField(ref _showDegrees, value)) { OnPropertyChanged(nameof(SelectedLabelMode)); Refresh(); } }
    }

    private bool _hidesDotLabels;

    /// <summary>Plain dots: nothing written in them (a setting).</summary>
    public bool HidesDotLabels
    {
        get => _hidesDotLabels;
        set { if (SetField(ref _hidesDotLabels, value)) OnPropertyChanged(nameof(SelectedLabelMode)); }
    }

    /// <summary>What the dots on the neck show (a setting): note names, degrees or nothing.</summary>
    public IReadOnlyList<Choice> LabelModes { get; } =
    [
        new(0, Strings.Labels_Notes, ""),
        new(1, Strings.Labels_Degrees, ""),
        new(2, Strings.Labels_None, ""),
    ];

    public Choice SelectedLabelMode
    {
        get => LabelModes[HidesDotLabels ? 2 : ShowDegrees ? 1 : 0];
        set
        {
            if (value is null) return;
            HidesDotLabels = (int)value.Value == 2;
            if ((int)value.Value < 2) ShowDegrees = (int)value.Value == 1;
        }
    }

    /// <summary>The current construction, stored as the base type: the view model never checks what it is.</summary>
    public MusicElement Current
    {
        get => _current;
        private set { _current = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanShare)); OnPropertyChanged(nameof(ShowsShare)); Refresh(); UpdateArpeggio(); }
    }

    public string Title => Current.Name;
    /// <summary>
    /// The mood text under the name. The title and the notes line above already show "A minor pentatonic" and
    /// its notes, so the "A minor pentatonic: A, C, D, E, G." part of Describe() is left out here.
    /// </summary>
    public string Description => WithoutNameAndNotes(Current.Describe(), Current.Name);

    public static string WithoutNameAndNotes(string description, string name)
    {
        if (!description.StartsWith(name + ": ", StringComparison.Ordinal)) return description;
        var end = description.IndexOf(". ", name.Length, StringComparison.Ordinal);
        return end < 0 ? description : description[(end + 2)..];
    }

    public string NotesText => string.Join("   ",
        Current.GetPitchClasses().Select(pc => $"{NoteNames.ToName(pc)} ({Current.GetDegreeLabel(pc)})"));

    public IReadOnlyList<FretDot> Dots
    {
        get => _dots;
        private set => SetField(ref _dots, value);
    }

    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    private void Rebuild()
    {
        if (_applying) return;
        try
        {
            Current = Build();
            Status = Strings.Status_Ready;
        }
        catch (EverpointException ex)
        {
            Logger.Warn($"Build failed: {ex.Message}");
            Status = ex.Message;
        }
    }

    private MusicElement Build() => _mode switch
    {
        BuildMode.Note => new Note(Root),
        BuildMode.Chord => new Chord(Root, (ChordQuality)SelectedQuality.Value,
            Extensions.Where(c => c.IsChecked).Select(c => c.Extension).ToList()),
        BuildMode.Scale => new Scale(Root, (ScaleType)SelectedScale.Value),
        BuildMode.Interval => new Interval(Root, (int)SelectedInterval.Value),
        BuildMode.Voicing => _voicing,
        BuildMode.Phrase => _phrase,
        _ => throw new InvalidOperationException(),
    };

    private void Refresh()
    {
        var rootless = IsVoicingMode && _voicing.IsEmpty;
        foreach (var n in Notes) n.IsSelected = n.PitchClass == Root && !rootless;

        UpdateShapeOptions();
        SyncPreset();
        if (Current is Phrase phrase)
        {
            ShowPhraseDots(phrase);
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Description));
            OnPropertyChanged(nameof(NotesText));
            return;
        }

        OnPropertyChanged(nameof(CanAddToEditor));
        var positions = IsolateShape && SelectedShape is { } shape
            ? ShapePositions(shape.Shape)
            : Current.GetPositions(Board);
        Dots = positions
            .Select(p => new FretDot(p.StringIndex, p.Fret,
                ShowDegrees ? p.Degree ?? "" : NoteNames.ToName(p.PitchClass),
                Degrees.Number(p.Degree ?? "", p.PitchClass - Current.Root), IsGhost: Exploring))
            .ToList();

        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(NotesText));
        Logger.Info($"Built {Current.GetType().Name}: {Current.Name}");
    }

    private void ShowPhraseDots(Phrase phrase) => Dots = Exploring ? AsGhosts(PhraseDots(phrase)) : PhraseDots(phrase);

    /// <summary>The step being played (or edited) in full colour, the rest of the phrase faint.</summary>
    private IReadOnlyList<FretDot> PhraseDots(Phrase phrase)
    {
        var focus = PlayingStep >= 0 ? PlayingStep : SelectedStep;
        var focusNotes = focus >= 0 && focus < phrase.Steps.Count ? phrase.Steps[focus].Notes : [];
        string Label(int pc) => ShowDegrees ? phrase.GetDegreeLabel(pc) : NoteNames.ToName(pc);
        var ghosts = GhostSteps(phrase, focus).SelectMany(s => s.Notes)
            .Where(n => !focusNotes.Any(f => f.StringIndex == n.StringIndex && f.Fret == n.Fret))
            .DistinctBy(n => (n.StringIndex, n.Fret))
            .Select(n => new FretDot(n.StringIndex, n.Fret, Label(n.PitchClass), Degrees.Number(n.PitchClass - phrase.Root), IsGhost: true));
        var focused = focusNotes.Select(n => new FretDot(n.StringIndex, n.Fret, Label(n.PitchClass), Degrees.Number(n.PitchClass - phrase.Root),
            SlideFrom: n is { Fret: > 0, Style.SlideFrom: not 0 and var from } ? Math.Clamp(n.Fret + (int)Math.Round(from), 1, 24) : null));
        if (focus == SelectedStep && PlayingStep < 0) focused = FingeredDots(focused, focusNotes); // fingers and a place being tried
        else focused = focused.Zip(focusNotes, (d, n) => d with { Finger = FingerLabel(n.Style) });
        return ghosts.Concat(focused).ToList();
    }

    // ---- Interface language (applied on the next start: every text is read once, when the window is built) ----

    public IReadOnlyList<Choice> Languages { get; } =
    [
        new("en", "English", "English"),
        new("uk", "Українська", "Українська"),
        new("de", "Deutsch", "Deutsch"),
        new("fr", "Français", "Français"),
    ];

    private Choice? _selectedLanguage;
    private string? _startLanguage;

    public Choice SelectedLanguage
    {
        get => _selectedLanguage ??= Languages.FirstOrDefault(l => (string)l.Value == CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? Languages[0];
        set
        {
            _startLanguage ??= (string)SelectedLanguage.Value;
            if (value is null || !SetField(ref _selectedLanguage, value)) return;
            var settings = AppSettings.Load();
            settings.Language = (string)value.Value;
            settings.Save();
            OnPropertyChanged(nameof(IsRestartNeeded));
        }
    }

    /// <summary>True after picking another language than the one the window was built in.</summary>
    public bool IsRestartNeeded => _startLanguage is not null && (string)SelectedLanguage.Value != _startLanguage;

    /// <summary>Raised by "Restart now"; the window restarts the application.</summary>
    public event EventHandler? RestartRequested;

    public ICommand RestartCommand => _restartCommand ??= new RelayCommand(() => RestartRequested?.Invoke(this, EventArgs.Empty));
    private ICommand? _restartCommand;

    // ---- Faint "what comes next" notes ----

    public enum GhostMode { Auto, Always, Off }

    public IReadOnlyList<Choice> GhostModes { get; } =
    [
        new(GhostMode.Auto, Strings.Ghost_Auto, Strings.GhostHint_Auto),
        new(GhostMode.Always, Strings.Ghost_Always, Strings.GhostHint_Always),
        new(GhostMode.Off, Strings.Ghost_Off, Strings.GhostHint_Off),
    ];

    private Choice? _ghostMode;

    public Choice SelectedGhostMode
    {
        get => _ghostMode ??= GhostModes[^1]; // off: the neck shows just the note being played
        set { if (value is not null && SetField(ref _ghostMode, value)) Refresh(); }
    }

    /// <summary>Below this tempo Auto shows no upcoming notes while playing (practising slowly: just the note being played).</summary>
    public const int AutoPreviewMinBpm = 100;

    /// <summary>A step shorter than this (in seconds) counts as "fast": no preview while playing in Auto.</summary>
    public const double FastStepSeconds = 0.22;

    /// <summary>
    /// Which steps are shown faintly next to the one in focus.
    /// Editing (not playing): short phrases show everything, songs the next few steps.
    /// Playing in Auto: only when the current note lasts long enough to look ahead — the next steps
    /// within about a second; in a fast run nothing extra, so the eye can follow the moving dot.
    /// </summary>
    private IEnumerable<PhraseStep> GhostSteps(Phrase phrase, int focus) =>
        UpcomingSteps(phrase, focus, PlayingStep >= 0, (GhostMode)SelectedGhostMode.Value, _playingPhrase?.Tempo ?? EffectiveTempo)
            .Select(i => phrase.Steps[i]);

    /// <summary>Indexes of the steps to show faintly (see <see cref="GhostSteps"/>).</summary>
    public static IReadOnlyList<int> UpcomingSteps(Phrase phrase, int focus, bool playing, GhostMode mode, int tempo)
    {
        if (mode == GhostMode.Off) return [];
        if (!playing || mode == GhostMode.Always)
            return phrase.Steps.Count <= 32
                ? Enumerable.Range(0, phrase.Steps.Count).ToList()
                : Enumerable.Range(Math.Max(0, focus + 1), Math.Max(0, Math.Min(6, phrase.Steps.Count - focus - 1))).ToList();

        if (focus < 0 || focus >= phrase.Steps.Count) return [];
        var here = tempo * phrase.TempoAt(phrase.StepStarts()[focus] + 1e-9) / phrase.Tempo; // follows tempo changes
        if (here < AutoPreviewMinBpm) return [];                                                  // slow playing: no preview
        if (phrase.Steps[focus].Duration.ToMilliseconds(tempo) / 1000.0 < FastStepSeconds) return []; // a fast run: no preview
        var ahead = new List<int>();
        var seconds = 0.0;
        for (var i = focus + 1; i < phrase.Steps.Count && seconds < 1.0 && ahead.Count < 4; i++)
        {
            ahead.Add(i);
            seconds += phrase.Steps[i].Duration.ToMilliseconds(tempo) / 1000.0;
        }
        return ahead;
    }

    // ---- Neck orientation ----

    private bool _flipNeck;

    /// <summary>Low E on top, like looking down at your own guitar.</summary>
    public bool FlipNeck
    {
        get => _flipNeck;
        set => SetField(ref _flipNeck, value);
    }

    private bool _followNotes = true;

    /// <summary>
    /// When the neck is wider than the screen (a phone), it scrolls by itself to the chosen shape and to the
    /// note that plays. On by default; off for those who'd rather move it themselves.
    /// </summary>
    public bool FollowNotes
    {
        get => _followNotes;
        set => SetField(ref _followNotes, value);
    }

    private bool _coloredStrings = true;

    /// <summary>A plucked string lights up in the degree colour of its note instead of white.</summary>
    public bool ColoredStrings
    {
        get => _coloredStrings;
        set => SetField(ref _coloredStrings, value);
    }

    private void OnExtensionToggled(ExtensionChipViewModel chip)
    {
        if (_mode != BuildMode.Chord || _applying) return;
        try
        {
            Current = Build();
            Status = Strings.Status_Ready;
        }
        catch (IncompatibleExtensionException ex)
        {
            chip.Reset(!chip.IsChecked); // undo the click, the chord stays as it was
            Status = ex.Message;
            Logger.Warn($"Extension rejected: {ex.Message}");
        }
    }

    private void OnFretClicked(object? parameter)
    {
        if (parameter is not (int stringIndex, int fret)) return;
        try
        {
            var pitchClass = Board.GetNoteAt(stringIndex, fret);
            var stringNumber = Board.StringCount - stringIndex; // guitarists count strings from the thinnest
            var name = NoteNames.ToName(pitchClass);
            if (Exploring || IsPlayView)
            {
                // trying notes out (or only reading the song): heard and lit with the chosen style, nothing written
                Status = string.Format(Strings.Status_FretClicked, name, stringNumber, fret);
                PlayExplored(stringIndex, fret);
                return;
            }

            // Note mode: the clicked note becomes the root. Voicing mode: the note is put on / taken off
            // that string. Other modes: the construction stays, so you can walk around it and listen.
            if (_mode == BuildMode.Phrase)
            {
                Status = string.Format(Strings.Status_FretClicked, name, stringNumber, fret);
                if (!ToggleInPhrase(stringIndex, fret)) return; // removed: stay quiet
            }
            else if (_mode == BuildMode.Voicing)
            {
                SetVoicing(_voicing.Toggle(Board, stringIndex, fret));
                Status = string.Format(Strings.Status_FretClicked, name, stringNumber, fret);
                if (!_voicing.Notes.Any(n => n.StringIndex == stringIndex && n.Fret == fret)) return; // removed: stay quiet
            }
            else if (_mode == BuildMode.Note)
            {
                Root = pitchClass;
                Status = string.Format(Strings.Status_FretClicked, name, stringNumber, fret);
            }
            else
            {
                Status = Current.GetPitchClasses().Contains(pitchClass)
                    ? string.Format(Strings.Status_NoteInConstruction, name, Current.GetDegreeLabel(pitchClass), Current.Name, stringNumber, fret)
                    : string.Format(Strings.Status_NoteOutside, name, Current.Name, stringNumber, fret);
            }

            // Play the exact pitch under the finger, not just "some A".
            var midi = Board.GetMidiAt(stringIndex, fret);
            Sounding = new SoundingString(stringIndex, fret, ++_pluckSerial);
            Play(new Note(midi % 12, midi / 12 - 1));
        }
        catch (FretOutOfRangeException ex)
        {
            Logger.Error("Fret click outside the board", ex);
        }
    }

    /// <summary>
    /// Builds something from a note (the fretboard's right-click menu): switches the mode, root and type at once.
    /// </summary>
    /// <param name="choice">Chord quality, scale type or interval size; null keeps the current one.</param>
    public void BuildFrom(int pitchClass, BuildMode mode, object? choice = null)
    {
        _applying = true;
        try
        {
            Root = pitchClass;
            ModeIndex = (int)mode;
            switch (mode)
            {
                case BuildMode.Chord when choice is ChordQuality q:
                    SelectedQuality = ChordQualities.First(c => (ChordQuality)c.Value == q);
                    break;
                case BuildMode.Scale when choice is ScaleType t:
                    SelectedScale = ScaleTypes.First(c => (ScaleType)c.Value == t);
                    break;
                case BuildMode.Interval when choice is int semitones:
                    SelectedInterval = IntervalSizes.First(c => (int)c.Value == semitones);
                    break;
            }
        }
        finally
        {
            _applying = false;
        }
        Rebuild();
        Logger.Info($"Built from note menu: {Current.Name}");
    }

    /// <summary>Plays the current construction. Which Play() runs depends on its real type.</summary>
    private void PlayCurrent()
    {
        if (_isTechnique) return; // Space on the guide plays nothing hidden
        if (Current is Phrase phrase)
        {
            TogglePhrasePlayback(phrase);
            return;
        }
        if (PlayTheory()) return;
        // played the way a guitarist would on the neck shown, every note lighting up as it sounds
        var route = TheoryRoute();
        if (route.IsEmpty) { Play(Current); return; }
        Play(route);
        _ = LightRouteAsync(route);
    }

    /// <summary>The dots on the neck now: the isolated shape, or everything.</summary>
    private IReadOnlyList<FretPosition> ShownPositions() =>
        IsolateShape && SelectedShape is { } shape ? ShapePositions(shape.Shape) : Current.GetPositions(Board);

    private int _routeSerial;

    /// <summary>
    /// Lights up each note of a route on the neck the moment it sounds, as if it were plucked by hand; the strings of
    /// a chord one after another from the thickest, with the renderer's strum delay. Only with the system player; otherwise <see cref="FollowArpeggio"/> does it.
    /// </summary>
    private async Task LightRouteAsync(Phrase route)
    {
        var serial = ++_routeSerial;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var starts = route.StepStarts();
        for (var i = 0; i < route.Steps.Count; i++)
        {
            var step = route.Steps[i];
            var at = route.SecondsAt(starts[i]);
            var hold = route.SecondsAt(starts[i] + step.Duration.Value) - at;
            var strings = step.Strummed.Select(n => (n.StringIndex, n.Fret)).ToList();
            for (var k = 0; k < strings.Count; k++)
            {
                var when = at + k * WaveRenderer.StrumMs / 1000.0;
                var wait = when - clock.Elapsed.TotalSeconds;
                if (wait > 0.002) await Task.Delay(TimeSpan.FromSeconds(wait));
                if (serial != _routeSerial) return; // played again or something else
                Sounding = new SoundingString(strings.Take(k + 1).ToList(), ++_pluckSerial, NoteSeconds: hold - (when - at));
            }
        }
    }

    private void Play(MusicElement element)
    {
        if (_sound is null) return;
        try
        {
            _sound.Play(element);
            Logger.Info($"Played {element.GetType().Name}: {element.Name}");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Sound playback failed", ex);
            Status = Strings.Error_Sound;
        }
    }

    private async Task SaveAsync()
    {
        if (_dialogs is null || _repository is null) return;
        // what came from the library (or a song just imported) is offered under its own name
        var origin = _origin is { } o && o.Mode == _mode ? o : null;
        var title = await _dialogs.AskTitleAsync(origin?.Title ?? Current.Name);
        if (title is null) return;
        try
        {
            var existing = _repository.LoadAll().FirstOrDefault(i => string.Equals(i.Title, title, StringComparison.CurrentCultureIgnoreCase));
            if (existing is not null && !await _dialogs.ConfirmOverwriteAsync(existing.Title)) return;
            var song = Current is Phrase && _song is not null ? origin?.SongFile : null; // a song keeps its file and track
            var item = new SavedConstruction(title, Current is Phrase edited ? edited.WithTempo((int)Bpm) : Current)
            {
                Tuning = Current is Phrase ? Board.Tuning.OpenStringsMidi : null,
                Id = existing?.Id ?? Guid.NewGuid(),
                SongFile = song,
                Track = song is null ? null : SelectedTrack?.Value as int?,
                VideoId = song is null ? null : _videoId,
                VideoShift = song is null ? 0 : _videoShift,
            };
            if (existing is not null) _repository.Replace(item);
            else _repository.Save(item);
            _origin = new Origin(title, song, _mode);
            Status = string.Format(Strings.Status_Saved, title);
        }
        catch (EverpointException ex)
        {
            Logger.Error("Save failed", ex);
            Status = ex.Message;
        }
    }

    private async Task OpenLibraryAsync()
    {
        if (_dialogs is null) return;
        var chosen = await _dialogs.ShowLibraryAsync(ToPublish());
        if (chosen is null) return;
        OpenConstruction(chosen);
        Status = string.Format(Strings.Status_Opened, chosen.Title);
        Logger.Info($"Opened from library: {chosen.Title}");
    }

    private void OpenConstruction(SavedConstruction chosen)
    {
        StopPhrase();
        LendTone(chosen.Tone);
        if (chosen.SongFile is { } songFile && _repository?.SongPath(songFile) is { } path && TryOpenSongCopy(path, chosen))
        {
            _origin = new Origin(chosen.Title, songFile, BuildMode.Phrase);
            SetVideo(chosen.VideoId, chosen.VideoShift);
        }
        else
        {
            if (chosen is { Element: Phrase _, Tuning: { } strings }) ApplyTuning(strings);
            Apply(chosen.Element);
            _origin = new Origin(chosen.Title, null, _mode);
        }
    }

    /// <summary>Puts a loaded element into the pickers (tab, root, type, chips) and shows it.</summary>
    internal void Apply(MusicElement element)
    {
        if (element is Voicing voicing)
        {
            SetVoicing(voicing);
            return;
        }
        if (element is Phrase phrase)
        {
            _song = null; DropCreatedBand(); // a phrase of its own: an opened song's band doesn't belong to it
            SetVideo(null, 0);
            OnSongChanged();
            Bpm = phrase.Tempo;
            _selectedMeter = Meters.FirstOrDefault(m => (int)m.Value == phrase.BeatsPerBar) ?? _selectedMeter;
            OnPropertyChanged(nameof(SelectedMeter));
            SetPhrase(phrase, -1);
            SelectFirstInPlay();
            ResetPhraseHistory();
            return;
        }
        _applying = true;
        try
        {
            Root = element.Root;
            switch (element)
            {
                case Chord chord:
                    ModeIndex = (int)BuildMode.Chord;
                    SelectedQuality = ChordQualities.First(c => (ChordQuality)c.Value == chord.Quality);
                    foreach (var chip in Extensions) chip.Reset(chord.Extensions.Contains(chip.Extension));
                    break;
                case Scale scale:
                    ModeIndex = (int)BuildMode.Scale;
                    SelectedScale = ScaleTypes.First(c => (ScaleType)c.Value == scale.Type);
                    break;
                case Interval interval:
                    ModeIndex = (int)BuildMode.Interval;
                    SelectedInterval = IntervalSizes.First(c => (int)c.Value == interval.Semitones);
                    break;
                default:
                    ModeIndex = (int)BuildMode.Note;
                    break;
            }
        }
        finally
        {
            _applying = false;
        }
        Current = element;
    }
}
