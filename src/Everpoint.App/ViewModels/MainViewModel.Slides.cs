using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>Slides of the selected step: from the note before, out of nowhere, away to nowhere.</summary>
public sealed partial class MainViewModel
{
    /// <summary>Semitones that stand for "out of nowhere" in <see cref="NoteStyle.SlideFrom"/>.</summary>
    private const int Nowhere = 3;

    /// <summary>The notes the slide menu is about and their styles (only a style while exploring).</summary>
    private IEnumerable<(VoicingNote? Note, NoteStyle Style)> StyledNotes =>
        Exploring ? [(null, _exploreStyle)]
        : HasSelectedStep ? _phrase.Steps[SelectedStep].Notes.Select(n => ((VoicingNote?)n, n.Style ?? new NoteStyle()))
        : [];

    /// <summary>How far the note right before on the same string is, in semitones; 0 = there is none to slide from.</summary>
    private int FromPrevious(VoicingNote? note) =>
        note is not null && !Exploring && SelectedStep > 0 && SelectedStep < _phrase.Steps.Count &&
        _phrase.Steps[SelectedStep - 1].Notes.FirstOrDefault(n => n.StringIndex == note.StringIndex) is { } before
            ? before.Midi - note.Midi
            : 0;

    private bool ComesFromPrevious(VoicingNote? note, NoteStyle style) =>
        style.SlideFrom != 0 && FromPrevious(note) is not 0 and var distance && (style.Legato || Math.Abs(distance - style.SlideFrom) < 0.5);

    public bool CanSlide => StyledNotes.Any(x => x.Note is not { Fret: 0 });
    public bool CanSlideOn => StyledNotes.Any(x => FromPrevious(x.Note) != 0);

    public bool HasSlide => StyledNotes.Any(x => x.Style.SlideFrom != 0 || x.Style.SlideOut != 0);

    /// <summary>The note before flows into this one.</summary>
    public bool IsSlideOn
    {
        get => StyledNotes.Any(x => ComesFromPrevious(x.Note, x.Style));
        set => SetStyle((note, s) => FromPrevious(note) is not 0 and var distance
            ? s with { SlideFrom = value ? distance : 0, Legato = value }
            : s);
    }

    public bool IsSlideFromBelow { get => ComesFromNowhere(-1); set => SlideFromNowhere(value ? -Nowhere : 0); }
    public bool IsSlideFromAbove { get => ComesFromNowhere(1); set => SlideFromNowhere(value ? Nowhere : 0); }
    public bool IsSlideDown { get => StyledNotes.Any(x => x.Style.SlideOut < 0); set => SlideAway(value ? -1 : 0); }
    public bool IsSlideUp { get => StyledNotes.Any(x => x.Style.SlideOut > 0); set => SlideAway(value ? 1 : 0); }

    private bool ComesFromNowhere(int side) =>
        StyledNotes.Any(x => Math.Sign(x.Style.SlideFrom) == side && !ComesFromPrevious(x.Note, x.Style));

    // an open string has no finger on it to slide
    private void SlideFromNowhere(int from) => SetStyle((note, s) => note is { Fret: 0 } ? s : s with { SlideFrom = from, Legato = false });
    private void SlideAway(int direction) => SetStyle((note, s) => note is { Fret: 0 } ? s : s with { SlideOut = direction });
}
