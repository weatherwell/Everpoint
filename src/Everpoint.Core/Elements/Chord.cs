using Everpoint.Core.Abstractions;

namespace Everpoint.Core.Elements;

/// <summary>Several notes sounding together. Stub: details to be implemented.</summary>
public class Chord : MusicElement, IPlayable, IFretboardRenderable
{
    public override string Name => throw new NotImplementedException();
    public override string Describe() => throw new NotImplementedException();
    public IReadOnlyList<int> GetMidiNotes() => throw new NotImplementedException();
    public IReadOnlySet<int> GetPitchClasses() => throw new NotImplementedException();
}
