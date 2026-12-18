using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>Slides, hammer-ons and pull-offs of the selected step's notes: from the note before, out of nowhere, away to nowhere.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Semitones that stand for "out of nowhere" in <see cref="NoteStyle.SlideFrom"/>.</summary>
    private const int Nowhere = 3;

    /// <summary>The chosen notes of the selected step and their styles (only a style while exploring).</summary>
    private IEnumerable<(VoicingNote? Note, NoteStyle Style)> StyledNotes =>
        Exploring ? [(null, _exploreStyle)]
        : IsMultiSelected ? StylableSteps.SelectMany(i => _phrase.Steps[i].Notes).Select(n => ((VoicingNote?)n, n.Style ?? new NoteStyle()))
        : HasSelectedStep ? _phrase.Steps[SelectedStep].Notes.Where(IsChosen).Select(n => ((VoicingNote?)n, n.Style ?? new NoteStyle()))
        : [];

    /// <summary>How far the note right before on the same string is, in semitones; 0 = there is none to slide from.</summary>
    private int FromPrevious(VoicingNote? note) =>
        note is not null && !Exploring && SelectedStep > 0 && SelectedStep < _phrase.Steps.Count &&
        _phrase.Steps[SelectedStep - 1].Notes.FirstOrDefault(n => n.StringIndex == note.StringIndex) is { } before
            ? before.Midi - note.Midi
            : 0;

    private bool ComesFromPrevious(VoicingNote? note, NoteStyle style) =>
        style.SlideFrom != 0 && FromPrevious(note) is not 0 and var distance && (style.Legato || Math.Abs(distance - style.SlideFrom) < 0.5);

    // ---- Hammer-on and pull-off: which one it is follows from the note before on the same string ----

    /// <summary>The note before on the string is lower: a finger can be hammered down onto this one. (Trying notes out: from nowhere.)</summary>
    public bool CanHammerOn => Exploring || !IsMultiSelected && IsHammerOn || !IsMultiSelected && StyledNotes.Any(x => FromPrevious(x.Note) < 0);

    /// <summary>The note before on the string is higher and sounds: its finger can be pulled off to this one.</summary>
    public bool CanPullOff => !IsMultiSelected && (IsPullOff || StyledNotes.Any(x => PullsOff(x.Note)));

    public bool IsHammerOn
    {
        get => StyledNotes.Any(x => x.Style is { Legato: true, SlideFrom: 0 } && FromPrevious(x.Note) <= 0);
        set => SetLegato(value, note => Exploring || FromPrevious(note) < 0, note => FromPrevious(note) <= 0);
    }

    public bool IsPullOff
    {
        get => StyledNotes.Any(x => x.Style is { Legato: true, SlideFrom: 0 } && FromPrevious(x.Note) > 0);
        set => SetLegato(value, PullsOff, note => FromPrevious(note) > 0);
    }

    private bool PullsOff(VoicingNote? note) =>
        FromPrevious(note) > 0 && _phrase.Steps[SelectedStep - 1].Notes.First(n => n.StringIndex == note!.StringIndex).Style is not { Dead: true };

    private void SetLegato(bool on, Func<VoicingNote?, bool> possible, Func<VoicingNote?, bool> isThisKind) => SetStyle((note, s) =>
        on && possible(note) ? s with { Legato = true, SlideFrom = 0, Dead = false }
        : !on && s.SlideFrom == 0 && isThisKind(note) ? s with { Legato = false }
        : s);

    public bool CanSlide => StyledNotes.Any(x => x.Note is not { Fret: 0 });
    public bool CanSlideOn => StyledNotes.Any(x => FromPrevious(x.Note) != 0);

    public bool HasSlide => StyledNotes.Any(x => x.Style.SlideFrom != 0 || x.Style.SlideOut != 0);

    /// <summary>The note before flows into this one.</summary>
    public bool IsSlideOn
    {
        get => StyledNotes.Any(x => ComesFromPrevious(x.Note, x.Style));
        set => SetStyle((note, s) => FromPrevious(note) is not 0 and var distance
            ? s with { SlideFrom = value ? distance : 0, Legato = value, Dead = !value && s.Dead }
            : s);
    }

    /// <summary>A shift slide: the note before glides here and this one is picked again on arrival, instead of flowing on.</summary>
    public bool IsSlideRepicked
    {
        get => StyledNotes.Any(x => ComesFromPrevious(x.Note, x.Style) && !x.Style.Legato);
        set => SetStyle((note, s) => ComesFromPrevious(note, s) ? s with { Legato = !value } : s);
    }

    public bool IsSlideFromBelow { get => ComesFromNowhere(-1); set => SlideFromNowhere(value ? -Nowhere : 0); }
    public bool IsSlideFromAbove { get => ComesFromNowhere(1); set => SlideFromNowhere(value ? Nowhere : 0); }
    public bool IsSlideDown { get => StyledNotes.Any(x => x.Style.SlideOut < 0); set => SlideAway(value ? -1 : 0); }
    public bool IsSlideUp { get => StyledNotes.Any(x => x.Style.SlideOut > 0); set => SlideAway(value ? 1 : 0); }

    private bool ComesFromNowhere(int side) =>
        StyledNotes.Any(x => Math.Sign(x.Style.SlideFrom) == side && !ComesFromPrevious(x.Note, x.Style));

    // an open string has no finger on it to slide
    private void SlideFromNowhere(int from) => SetStyle((note, s) => note is { Fret: 0 } ? s : s with { SlideFrom = from, Legato = false, Dead = from == 0 && s.Dead });
    private void SlideAway(int direction) => SetStyle((note, s) => note is { Fret: 0 } ? s : s with { SlideOut = direction, Dead = direction == 0 && s.Dead });
}
