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
using Interval = Everpoint.Core.Model.Interval;

namespace Everpoint.App.ViewModels;

public enum BuildMode { Note, Chord, Scale, Interval, Voicing }

public sealed class MainViewModel : ViewModelBase
{
    private int _root = 9; // A
    private BuildMode _mode = BuildMode.Chord;
    private Choice _selectedQuality;
    private Choice _selectedScale;
    private Choice _selectedInterval;
    private bool _showDegrees;
    private string _status = Strings.Status_Ready;
    private MusicElement _current;
    private IReadOnlyList<FretDot> _dots = [];
    private SoundingString? _sounding;
    private Voicing _voicing = Voicing.Empty;
    private double _visibleFrets = 24;
    private bool _isolateShape;
    private IReadOnlyList<ShapeChoice> _shapeOptions = [];
    private ShapeChoice? _selectedShape;
    private string _shapeTitle = "";
    private int _pluckSerial;

    private readonly SoundService? _sound;
    private readonly MetronomeService? _metronome;
    private double _bpm = 100;
    private bool _isMetronomeRunning;
    private ColorSlotViewModel _selectedSlot = null!;
    private IReadOnlyList<Color> _dotColors = [];
    private readonly IElementRepository? _repository;
    private IDialogService? _dialogs;
    private bool _applying; // true while a loaded element is being put into the UI

    /// <param name="sound">Null = silent (design time, tests).</param>
    /// <param name="repository">Null = no library.</param>
    public MainViewModel(SoundService? sound = null, IElementRepository? repository = null, MetronomeService? metronome = null)
    {
        _sound = sound;
        _metronome = metronome;
        _repository = repository;
        Board = new Fretboard(fretCount: 24); // the neck picture has 24 frets
        Notes = new(Enumerable.Range(0, 12).Select(pc => new NoteButtonViewModel(pc)));
        ChordQualities = Enum.GetValues<ChordQuality>()
            .Select(q => new Choice(q, TitleCase(q.DisplayName()), q.Mood())).ToList();
        ScaleTypes = Enum.GetValues<ScaleType>()
            .Select(t => new Choice(t, TitleCase(t.DisplayName()), t.Mood())).ToList();
        IntervalSizes = Enumerable.Range(1, 12)
            .Select(n => new Interval(0, n))
            .Select(i => new Choice(i.Semitones, TitleCase(i.IntervalName),
                $"{string.Format(Strings.Hint_Semitones, i.Semitones)}. {i.Mood}")).ToList();
        Modes =
        [
            new ModeItem(Strings.Tab_Note),
            new ModeItem(Strings.Tab_Chord),
            new ModeItem(Strings.Tab_Scale),
            new ModeItem(Strings.Tab_Interval),
            new ModeItem(Strings.Tab_Voicing),
        ];
        Extensions = new(Enum.GetValues<ChordExtension>().Select(e => new ExtensionChipViewModel(e, OnExtensionToggled)));

        _selectedQuality = ChordQualities[(int)ChordQuality.Minor];
        _selectedScale = ScaleTypes[(int)ScaleType.MinorPentatonic];
        _selectedInterval = IntervalSizes[6]; // perfect fifth

        // Dot colours: darker, saturated tones that sit well on the blue neck.
        ColorSlots = new(new (DegreeRole role, string label, string hex)[]
        {
            (DegreeRole.Root, Strings.Color_Root, "#E0753A"),
            (DegreeRole.Third, Strings.Color_Third, "#4C63E8"),
            (DegreeRole.Fifth, Strings.Color_Fifth, "#2E8FC4"),
            (DegreeRole.Seventh, Strings.Color_Seventh, "#8A55D9"),
            (DegreeRole.Other, Strings.Color_Other, "#4E5B85"),
        }.Select(x => new ColorSlotViewModel(x.role, x.label, Color.Parse(x.hex))));
        Palette = new[]
        {
            "#E0753A", "#D9A23A", "#C94F5B", "#D45A99", "#8A55D9", "#6B5CE8",
            "#4C63E8", "#2E8FC4", "#2FA39A", "#3E9E5F", "#4E5B85", "#8A8F9C",
        }.Select(h => new PaletteColor(Color.Parse(h))).ToList();
        SelectColorSlotCommand = new RelayCommand(p => { if (p is ColorSlotViewModel slot) SelectedSlot = slot; });
        ApplyColorCommand = new RelayCommand(p =>
        {
            if (p is not PaletteColor c) return;
            SelectedSlot.Color = c.Color;
            UpdateDotColors();
        });
        SelectedSlot = ColorSlots[0];
        UpdateDotColors();

        ToggleMetronomeCommand = new RelayCommand(ToggleMetronome);
        ClearVoicingCommand = new RelayCommand(() => SetVoicing(Voicing.Empty));
        EditAsVoicingCommand = new RelayCommand(EditAsVoicing);

        SelectRootCommand = new RelayCommand(p => { if (p is int pc) Root = pc; });
        FretClickedCommand = new RelayCommand(OnFretClicked);
        PlayCommand = new RelayCommand(PlayCurrent);
        SaveCommand = new RelayCommand(async () => await SaveAsync());
        LibraryCommand = new RelayCommand(async () => await OpenLibraryAsync());

        _current = Build();
        Refresh();
    }

    /// <summary>"natural minor" → "Natural Minor" (list labels only; names like "E minor pentatonic" stay as they are).</summary>
    private static string TitleCase(string text) =>
        string.Join(' ', text.Split(' ').Select(w => w.Length > 0 && char.IsLetter(w[0]) ? char.ToUpperInvariant(w[0]) + w[1..] : w)); // "4th" stays "4th"

    public Fretboard Board { get; }
    public ObservableCollection<NoteButtonViewModel> Notes { get; }
    public IReadOnlyList<ModeItem> Modes { get; }
    public IReadOnlyList<Choice> ChordQualities { get; }
    public IReadOnlyList<Choice> ScaleTypes { get; }
    public IReadOnlyList<Choice> IntervalSizes { get; }
    public ObservableCollection<ExtensionChipViewModel> Extensions { get; }

    public ICommand SelectRootCommand { get; }
    public ICommand FretClickedCommand { get; }
    public ICommand PlayCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand LibraryCommand { get; }

    /// <summary>Set by the window once it exists (dialogs need an owner window).</summary>
    public void AttachDialogs(IDialogService dialogs) => _dialogs = dialogs;

    public int Root
    {
        get => _root;
        set
        {
            if (value == _root) return;
            // A voicing keeps its shape: picking another root slides it along the neck.
            if (_mode == BuildMode.Voicing && !_applying && !_voicing.IsEmpty)
                _voicing = (Voicing)_voicing.Transpose(new Note(value));
            if (SetField(ref _root, value)) Rebuild();
        }
    }

    public int ModeIndex
    {
        get => (int)_mode;
        set
        {
            if (value < 0 || !SetField(ref _mode, (BuildMode)value)) return;
            OnPropertyChanged(nameof(IsNoteMode));
            OnPropertyChanged(nameof(IsChordMode));
            OnPropertyChanged(nameof(IsScaleMode));
            OnPropertyChanged(nameof(IsIntervalMode));
            OnPropertyChanged(nameof(IsVoicingMode));
            OnPropertyChanged(nameof(CanEditAsVoicing));
            Rebuild();
        }
    }

    public bool IsNoteMode => _mode == BuildMode.Note;
    public bool IsChordMode => _mode == BuildMode.Chord;
    public bool IsScaleMode => _mode == BuildMode.Scale;
    public bool IsIntervalMode => _mode == BuildMode.Interval;
    public bool IsVoicingMode => _mode == BuildMode.Voicing;

    // ---- Voicings (several notes at once) ----

    public ICommand ClearVoicingCommand { get; private set; } = null!;
    public ICommand EditAsVoicingCommand { get; private set; } = null!;

    /// <summary>A chord shown as an isolated shape can be turned into an editable voicing.</summary>
    public bool CanEditAsVoicing => IsChordMode && IsolateShape && SelectedShape?.Shape is RootWindowShape;

    private void SetVoicing(Voicing voicing)
    {
        _voicing = voicing;
        _applying = true;
        try
        {
            if (!voicing.IsEmpty) Root = voicing.Root; // the bass note; no rebuild while applying
            ModeIndex = (int)BuildMode.Voicing;
        }
        finally
        {
            _applying = false;
        }
        Current = voicing;
    }

    private void EditAsVoicing()
    {
        if (Current is not Chord chord || SelectedShape?.Shape is not RootWindowShape shape) return;
        SetVoicing(Voicing.FromShape(Board, chord, shape));
        Status = string.Format(Strings.Status_VoicingFromShape, chord.Name);
    }

    // ---- Dot colours ----

    public ObservableCollection<ColorSlotViewModel> ColorSlots { get; }
    public IReadOnlyList<PaletteColor> Palette { get; }
    public ICommand SelectColorSlotCommand { get; }
    public ICommand ApplyColorCommand { get; }

    public ColorSlotViewModel SelectedSlot
    {
        get => _selectedSlot;
        set
        {
            if (value is null || !SetField(ref _selectedSlot, value)) return;
            foreach (var s in ColorSlots) s.IsSelected = ReferenceEquals(s, value);
        }
    }

    /// <summary>Colours by <see cref="DegreeRole"/> (index = role), for the fretboard.</summary>
    public IReadOnlyList<Color> DotColors
    {
        get => _dotColors;
        private set => SetField(ref _dotColors, value);
    }

    private void UpdateDotColors() => DotColors = ColorSlots.OrderBy(s => s.Role).Select(s => s.Color).ToList();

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
            if (IsMetronomeRunning) _metronome?.Start((int)bpm); // change tempo on the fly
        }
    }

    public string BpmText => string.Format(Strings.Metronome_Bpm, (int)_bpm);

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
            if (IsMetronomeRunning) _metronome?.Stop();
            else _metronome?.Start((int)Bpm);
            IsMetronomeRunning = !IsMetronomeRunning;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Logger.Error("Metronome failed", ex);
            Status = Strings.Error_Sound;
        }
    }

    // ---- Isolated shapes ----

    /// <summary>Show one shape (a 3NPS pattern, a pentatonic box, the area around one root) instead of the whole neck.</summary>
    public bool IsolateShape
    {
        get => _isolateShape;
        set
        {
            if (!SetField(ref _isolateShape, value)) return;
            OnPropertyChanged(nameof(IsShapePickerVisible));
            OnPropertyChanged(nameof(CanEditAsVoicing));
            Refresh();
        }
    }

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
        }
    }

    public string ShapeTitle
    {
        get => _shapeTitle;
        private set => SetField(ref _shapeTitle, value);
    }

    public bool IsShapePickerVisible => IsolateShape && ShapeOptions.Count > 0;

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
            if (SetField(ref _visibleFrets, frets)) OnPropertyChanged(nameof(VisibleFretsText));
        }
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
        set { if (value is not null && SetField(ref _selectedQuality, value)) Rebuild(); }
    }

    public Choice SelectedScale
    {
        get => _selectedScale;
        set { if (value is not null && SetField(ref _selectedScale, value)) Rebuild(); }
    }

    public Choice SelectedInterval
    {
        get => _selectedInterval;
        set { if (value is not null && SetField(ref _selectedInterval, value)) Rebuild(); }
    }

    public bool ShowDegrees
    {
        get => _showDegrees;
        set { if (SetField(ref _showDegrees, value)) Refresh(); }
    }

    /// <summary>The current construction, stored as the base type: the view model never checks what it is.</summary>
    public MusicElement Current
    {
        get => _current;
        private set { _current = value; OnPropertyChanged(); Refresh(); }
    }

    public string Title => Current.Name;
    public string Description => Current.Describe();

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
        _ => throw new InvalidOperationException(),
    };

    private void Refresh()
    {
        foreach (var n in Notes) n.IsSelected = n.PitchClass == Root;

        UpdateShapeOptions();
        var positions = IsolateShape && SelectedShape is { } shape
            ? shape.Shape.Positions(Board, Current)
            : Current.GetPositions(Board);

        Dots = positions
            .Select(p => new FretDot(p.StringIndex, p.Fret,
                ShowDegrees ? p.Degree ?? "" : NoteNames.ToName(p.PitchClass),
                Degrees.Role(p.PitchClass - Current.Root)))
            .ToList();

        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(NotesText));
        Logger.Info($"Built {Current.GetType().Name}: {Current.Name}");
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

            // Note mode: the clicked note becomes the root. Voicing mode: the note is put on / taken off
            // that string. Other modes: the construction stays, so you can walk around it and listen.
            if (_mode == BuildMode.Voicing)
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
        // A voicing lights up every string it rings on.
        if (Current is Voicing { IsEmpty: false } v)
            Sounding = new SoundingString(v.Notes.Select(n => (n.StringIndex, n.Fret)).ToList(), ++_pluckSerial);
        Play(Current);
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
        var title = await _dialogs.AskTitleAsync(Current.Name);
        if (title is null) return;
        try
        {
            _repository.Save(new SavedConstruction(title, Current));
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
        var chosen = await _dialogs.ShowLibraryAsync();
        if (chosen is null) return;
        Apply(chosen.Element);
        Status = string.Format(Strings.Status_Opened, chosen.Title);
        Logger.Info($"Opened from library: {chosen.Title}");
    }

    /// <summary>Puts a loaded element into the pickers (tab, root, type, chips) and shows it.</summary>
    private void Apply(MusicElement element)
    {
        if (element is Voicing voicing)
        {
            SetVoicing(voicing);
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
