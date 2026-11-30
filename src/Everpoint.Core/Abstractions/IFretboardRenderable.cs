namespace Everpoint.Core.Abstractions;

/// <summary>
/// Something that can be shown on a guitar fretboard.
/// </summary>
public interface IFretboardRenderable
{
    /// <summary>Pitch classes (0 = C ... 11 = B) to highlight on the fretboard.</summary>
    IReadOnlySet<int> GetPitchClasses();
}
