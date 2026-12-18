using System.Text.Json.Serialization;

namespace Everpoint.Core.Model;

/// <summary>
/// How one note of a tab is played (mostly from Guitar Pro files). A note without a style rings freely
/// until the same string is played again — that is how notes made in Everpoint itself behave.
/// </summary>
/// <param name="LetRing">Keep ringing after its duration (until the string is played again).</param>
/// <param name="PalmMute">Muted with the side of the picking hand: dark and short ("chug").</param>
/// <param name="Dead">A muted "x": a percussive click without pitch.</param>
/// <param name="Staccato">Cut short: about half its written length.</param>
/// <param name="Legato">Hammer-on / pull-off / legato slide: sounds without a new pick attack.</param>
/// <param name="SlideFrom">
/// Slides into the note from this many semitones away. With <paramref name="Legato"/> the note before flows into it
/// without a new pick; without, it is picked on arrival. ±3 with no such note before it: out of nowhere, −3 from below
/// (the headstock's side), 3 from above (the body's side).
/// </param>
/// <param name="HarmonicShift">A harmonic: sounds this many semitones above the fretted pitch, bell-like. 0 with a
/// <paramref name="Harmonic"/>: exactly the fretted pitch, like the natural one over fret 12.</param>
/// <param name="Accent">1 = accented (louder), −1 = ghost note (quieter).</param>
/// <param name="SlideOut">Slides away to nowhere at its end: −1 down, towards the headstock, 1 up, towards the body.</param>
/// <param name="Finger">Which finger of the fretting hand holds it: 0 = not said, 1 index … 4 little, 5 thumb. Not heard.</param>
/// <param name="Harmonic">Which kind of harmonic. None with a <paramref name="HarmonicShift"/>: saved before kinds were known.</param>
public sealed record NoteStyle(
    bool LetRing = false, bool PalmMute = false, bool Dead = false, bool Staccato = false, bool Legato = false,
    double SlideFrom = 0, int HarmonicShift = 0, int Accent = 0, int SlideOut = 0,
    HarmonicKind Harmonic = HarmonicKind.None, int Finger = 0)
{
    /// <summary>The fretting hand's fingers for <see cref="Finger"/>: none, index 1 … little 4, and the thumb over the neck.</summary>
    public const int Thumb = 5;

    [JsonIgnore]
    public bool IsHarmonic => Harmonic != HarmonicKind.None || HarmonicShift != 0;

    /// <summary>The same style for a note at a fret: a natural harmonic is as high as the fret says, or none where there is none.</summary>
    public NoteStyle At(int fret) =>
        Harmonic != HarmonicKind.Natural ? this
        : Harmonics.NaturalShift(fret) is { } shift ? this with { HarmonicShift = shift }
        : this with { Harmonic = HarmonicKind.None, HarmonicShift = 0 };

    /// <summary>Tab symbols for the strip: "LR", "PM", "x", "h/p", "sl", "sl↘", "N.H.", "stac.", ">".</summary>
    [JsonIgnore]
    public IEnumerable<string> Marks
    {
        get
        {
            if (PalmMute) yield return "PM";
            if (Dead) yield return "x";
            if (SlideFrom != 0) yield return "sl";
            else if (Legato) yield return "h/p";
            if (SlideOut != 0) yield return SlideOut < 0 ? "sl↘" : "sl↗";
            if (IsHarmonic)
                yield return Harmonic switch
                {
                    HarmonicKind.Natural => "N.H.",
                    HarmonicKind.Artificial => "A.H.",
                    HarmonicKind.Pinch => "P.H.",
                    HarmonicKind.Semi => "S.H.",
                    HarmonicKind.Tap => "T.H.",
                    HarmonicKind.Feedback => "Fdbk.",
                    _ => "harm.",
                };
            if (Staccato) yield return "stac.";
            if (Accent > 0) yield return ">";
            if (LetRing) yield return "LR";
        }
    }
}

/// <summary>A note handed to an audio player: pitch, string, how long it is held, and how it is played.</summary>
/// <param name="IsOpen">An open string: a bend or vibrato of the notes it sounds with leaves it alone.</param>
/// <param name="Technique">Its own bend and/or vibrato.</param>
public sealed record PlayedNote(double Frequency, int StringIndex, int HoldMs, NoteStyle? Style = null, bool IsOpen = false,
    Articulation? Technique = null);
