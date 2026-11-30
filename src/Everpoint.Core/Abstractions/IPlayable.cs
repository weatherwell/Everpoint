namespace Everpoint.Core.Abstractions;

/// <summary>
/// Something that can be played back as a sequence of pitches (MIDI note numbers).
/// </summary>
public interface IPlayable
{
    /// <summary>MIDI note numbers to play, in order.</summary>
    IReadOnlyList<int> GetMidiNotes();
}
