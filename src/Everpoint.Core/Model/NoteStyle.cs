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
/// <param name="SlideFrom">Glides into the note from this many semitones away (−3 = from below).</param>
/// <param name="HarmonicShift">A harmonic: sounds this many semitones above the fretted pitch, bell-like.</param>
/// <param name="Accent">1 = accented (louder), −1 = ghost note (quieter).</param>
public sealed record NoteStyle(
    bool LetRing = false, bool PalmMute = false, bool Dead = false, bool Staccato = false, bool Legato = false,
    double SlideFrom = 0, int HarmonicShift = 0, int Accent = 0)
{
    /// <summary>Tab symbols for the strip: "LR", "PM", "x", "h/p", "sl", "harm.", "stac.", ">".</summary>
    [JsonIgnore]
    public IEnumerable<string> Marks
    {
        get
        {
            if (PalmMute) yield return "PM";
            if (Dead) yield return "x";
            if (Legato) yield return "h/p";
            if (SlideFrom != 0) yield return "sl";
            if (HarmonicShift != 0) yield return "harm.";
            if (Staccato) yield return "stac.";
            if (Accent > 0) yield return ">";
            if (LetRing) yield return "LR";
        }
    }
}

/// <summary>A note handed to an audio player: pitch, string, how long it is held, and how it is played.</summary>
/// <param name="IsOpen">An open string: a bend or vibrato of the notes it sounds with leaves it alone.</param>
public sealed record PlayedNote(double Frequency, int StringIndex, int HoldMs, NoteStyle? Style = null, bool IsOpen = false);
