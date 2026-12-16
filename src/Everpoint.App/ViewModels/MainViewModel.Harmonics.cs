using Everpoint.App.Localization;
using Everpoint.Core.Model;

namespace Everpoint.App.ViewModels;

/// <summary>Harmonics of the selected step's notes: which kind, and how high the ones made with the picking hand sound.</summary>
public sealed partial class MainViewModel
{
    public bool HasHarmonic => StyledNotes.Any(x => x.Style.IsHarmonic);

    /// <summary>A natural harmonic rings only over certain frets. (Trying notes out: wherever there is one.)</summary>
    public bool CanNaturalHarmonic => Exploring || StyledNotes.Any(x => x.Note is { } n && Harmonics.NaturalShift(n.Fret) is not null);

    public bool IsNaturalHarmonic { get => IsHarmonic(HarmonicKind.Natural); set => SetHarmonic(HarmonicKind.Natural, value); }
    public bool IsArtificialHarmonic { get => IsHarmonic(HarmonicKind.Artificial); set => SetHarmonic(HarmonicKind.Artificial, value); }
    public bool IsPinchHarmonic { get => IsHarmonic(HarmonicKind.Pinch); set => SetHarmonic(HarmonicKind.Pinch, value); }
    public bool IsSemiHarmonic { get => IsHarmonic(HarmonicKind.Semi); set => SetHarmonic(HarmonicKind.Semi, value); }
    public bool IsTapHarmonic { get => IsHarmonic(HarmonicKind.Tap); set => SetHarmonic(HarmonicKind.Tap, value); }

    private bool IsHarmonic(HarmonicKind kind) => StyledNotes.Any(x => x.Style.Harmonic == kind);

    private void SetHarmonic(HarmonicKind kind, bool on) => SetStyle((note, s) =>
    {
        if (!on) return s.Harmonic == kind ? s with { Harmonic = HarmonicKind.None, HarmonicShift = 0 } : s;
        if (kind == HarmonicKind.Natural)
        {
            var shift = note is null ? 0 : Harmonics.NaturalShift(note.Fret); // trying out: known once a fret is touched
            return shift is null ? s : s with { Harmonic = kind, HarmonicShift = shift.Value, Dead = false };
        }
        return s with { Harmonic = kind, HarmonicShift = Harmonics.UsualHeight(kind), Dead = false };
    });

    // ---- How high: where the picking hand touches the string ----

    private static bool HasHeight(NoteStyle s) => s.IsHarmonic && s.Harmonic != HarmonicKind.Natural;

    public bool CanChooseHarmonicHeight => StyledNotes.Any(x => HasHeight(x.Style));

    public IReadOnlyList<Choice> HarmonicHeights { get; } =
    [
        new(Harmonics.Heights[0], Strings.Harmonic_Octave, Strings.HarmonicHint_Octave),
        new(Harmonics.Heights[1], Strings.Harmonic_OctaveFifth, Strings.HarmonicHint_OctaveFifth),
        new(Harmonics.Heights[2], Strings.Harmonic_TwoOctaves, Strings.HarmonicHint_TwoOctaves),
        new(Harmonics.Heights[3], Strings.Harmonic_TwoOctavesThird, Strings.HarmonicHint_TwoOctavesThird),
    ];

    /// <summary>Null when there is none, when the notes differ, or for a rarer height from a file.</summary>
    public Choice? SelectedHarmonicHeight
    {
        get => StyledNotes.Where(x => HasHeight(x.Style)).Select(x => x.Style.HarmonicShift).Distinct().ToList() is [var one]
            ? HarmonicHeights.FirstOrDefault(h => (int)h.Value == one) : null;
        set
        {
            if (value is null || value == SelectedHarmonicHeight) return;
            SetStyle((_, s) => HasHeight(s) ? s with { HarmonicShift = (int)value.Value } : s);
        }
    }
}
