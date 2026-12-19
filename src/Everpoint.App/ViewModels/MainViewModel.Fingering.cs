using System.Windows.Input;
using Everpoint.App.Controls;
using Everpoint.App.Localization;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>
/// Experimental: fingering by hand. Which finger holds a note (shown on its dot), and where else on the neck the same
/// note is: on the next string five frets lower (four from the G to the B), on the one before five higher… Each place is
/// tried out on the neck and heard before it is kept; the jumps from the note before and to the next one tell which
/// place the hand likes best.
/// </summary>
public sealed partial class MainViewModel
{
    public IReadOnlyList<Choice> Fingers { get; } =
    [
        new(0, "–", Strings.Finger_None),
        new(1, "1", Strings.Finger_Index),
        new(2, "2", Strings.Finger_Middle),
        new(3, "3", Strings.Finger_Ring),
        new(4, "4", Strings.Finger_Little),
        new(NoteStyle.Thumb, "T", Strings.Finger_Thumb),
    ];

    internal static string FingerLabel(NoteStyle? style) => style?.Finger switch
    {
        >= 1 and <= 4 and var f => f.ToString(),
        NoteStyle.Thumb => "T",
        _ => "",
    };

    public bool CanFinger => !Exploring && !IsMultiSelected && _mode == BuildMode.Phrase && HasSelectedStep && StyledNotes.Any(x => x.Note is { Fret: > 0 });

    public bool HasFingering => CanFinger && (StyledNotes.Any(x => x.Style.Finger != 0) || _tryPlace is not null);

    public Choice? SelectedFinger
    {
        get => CanFinger ? Fingers.FirstOrDefault(f => (int)f.Value == StyledNotes.Select(x => x.Style.Finger).FirstOrDefault()) : null;
        set
        {
            if (value is null || !CanFinger) return;
            SetStyle((note, s) => note is { Fret: 0 } ? s : s with { Finger = (int)value.Value }); // nothing holds an open string
            OnFingeringChanged();
        }
    }

    // ---- Where else the note is ----

    /// <summary>The note whose place is being chosen: the one picked, or the only one of the step.</summary>
    private VoicingNote? PlacedNote =>
        !CanFinger ? null
        : _phrase.Steps[SelectedStep].Notes is var notes && _selectedString >= 0 ? notes.FirstOrDefault(n => n.StringIndex == _selectedString)
        : notes.Count == 1 ? notes[0]
        : null;

    /// <summary>A chord: a single note of it has to be picked first.</summary>
    public bool NeedsOneNote => CanFinger && PlacedNote is null;

    private (int String, int Fret)? _tryPlace;
    private IReadOnlyList<Choice> _places = [];

    /// <summary>Every place on the neck where the note sounds the same, from the thickest string; the written one first marked.</summary>
    public IReadOnlyList<Choice> Places => _places;

    public bool HasPlaces => _places.Count > 1;

    public Choice? SelectedPlace
    {
        get => PlacedNote is { } note ? _places.FirstOrDefault(p => p.Value.Equals(_tryPlace ?? (note.StringIndex, note.Fret))) : null;
        set
        {
            if (value?.Value is not (int s, int fret) || PlacedNote is not { } note) return;
            var place = (s, fret) == (note.StringIndex, note.Fret) ? ((int, int)?)null : (s, fret);
            if (place == _tryPlace) return;
            _tryPlace = place;
            OnFingeringChanged();
            Refresh();
            // heard where it is tried
            var step = _phrase.Steps[SelectedStep];
            Play(new Phrase([new PhraseStep(step.Duration, [note with { StringIndex = s, Fret = fret, Style = note.Style?.At(fret) }])], (int)Bpm, _phrase.BeatsPerBar));
        }
    }

    /// <summary>A place other than the written one is being tried out.</summary>
    public bool IsTryingPlace => _tryPlace is not null;

    public ICommand KeepPlaceCommand => _keepPlaceCommand ??= new RelayCommand(KeepPlace);
    public ICommand BackToWrittenPlaceCommand => _backPlaceCommand ??= new RelayCommand(() => { if (_tryPlace is null) return; _tryPlace = null; OnFingeringChanged(); Refresh(); });
    private ICommand? _keepPlaceCommand, _backPlaceCommand;

    private void KeepPlace()
    {
        if (_tryPlace is not var (s, fret) || PlacedNote is not { } note) return;
        _tryPlace = null;
        var step = _phrase.Steps[SelectedStep];
        var moved = note with { StringIndex = s, Fret = fret, Style = note.Style?.At(fret) is { } style && fret == 0 ? style with { Finger = 0 } : note.Style?.At(fret) };
        if (fret == 0) moved = moved with { Technique = null };
        var stringWas = _selectedString;
        SetPhrase(_phrase.Replace(SelectedStep, step.WithNotes([.. step.Notes.Select(n => n == note ? moved : n)])), SelectedStep);
        if (stringWas >= 0) _selectedString = s; // the same note stays picked
        OnFingeringChanged();
        Refresh();
    }

    /// <summary>Selection or the phrase changed: the place being tried belongs to the note before.</summary>
    private void OnFingeringChanged()
    {
        if (_tryPlace is not null && PlacedNote is null) _tryPlace = null;
        var places = PlacedNote is { } note ? PlacesOf(note) : [];
        if (!places.SequenceEqual(_places))
        {
            _places = places; // only when they differ: a new list would drop what the picker has chosen
            OnPropertyChanged(nameof(Places));
        }
        foreach (var name in new[] { nameof(CanFinger), nameof(HasFingering), nameof(SelectedFinger), nameof(NeedsOneNote), nameof(HasPlaces),
            nameof(SelectedPlace), nameof(IsTryingPlace) })
            OnPropertyChanged(name);
    }

    private IReadOnlyList<Choice> PlacesOf(VoicingNote note)
    {
        var step = _phrase.Steps[SelectedStep];
        var last = Math.Min(Board.FretCount, (int)VisibleFrets);
        var places = new List<Choice>();
        for (var s = Board.StringCount - 1; s >= 0; s--)
        {
            var fret = note.Midi - Board.Tuning.OpenStringsMidi[s];
            if (fret < 0 || fret > last) continue;
            if (s != note.StringIndex && step.Notes.Any(n => n.StringIndex == s)) continue; // that string is taken in the chord
            var written = s == note.StringIndex;
            var label = string.Format(Strings.Fingering_Place, Board.StringCount - s, fret);
            places.Add(new Choice((s, fret), written ? label + " ●" : label, Jumps(fret, written)));
        }
        return places;
    }

    /// <summary>How far the hand moves to get there from the note before and from there to the next one.</summary>
    private string Jumps(int fret, bool written)
    {
        static int? Nearest(PhraseStep? step, int fret) =>
            step?.Notes.Where(n => n.Fret > 0).Select(n => (int?)Math.Abs(n.Fret - fret)).Min();
        PhraseStep? Near(int from, int by)
        {
            for (var i = from + by; i >= 0 && i < _phrase.Steps.Count; i += by)
                if (_phrase.Steps[i] is { IsRest: false, Tied: false } step) return step;
            return null;
        }
        var before = fret == 0 ? null : Nearest(Near(SelectedStep, -1), fret);
        var after = fret == 0 ? null : Nearest(Near(SelectedStep, 1), fret);
        var text = string.Format(Strings.Fingering_Jumps, before?.ToString() ?? "–", after?.ToString() ?? "–");
        return written ? Strings.Fingering_Written + " · " + text : text;
    }

    /// <summary>The selected step's dots with the place being tried instead of the written one, and the finger on each.</summary>
    private IEnumerable<FretDot> FingeredDots(IEnumerable<FretDot> focused, IReadOnlyList<VoicingNote> notes)
    {
        foreach (var dot in focused)
        {
            var note = notes.FirstOrDefault(n => n.StringIndex == dot.StringIndex && n.Fret == dot.Fret);
            var finger = FingerLabel(note?.Style);
            if (note is not null && note == PlacedNote && _tryPlace is var (s, fret))
            {
                yield return dot with { IsGhost = true, Finger = "" };                       // where it is written, faint
                yield return dot with { StringIndex = s, Fret = fret, Finger = fret == 0 ? "" : finger };
            }
            else yield return dot with { Finger = finger };
        }
    }
}
