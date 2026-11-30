using Everpoint.Core.Abstractions;

namespace Everpoint.Core.Elements;

/// <summary>A single note. Stub: details to be implemented.</summary>
public class Note : MusicElement, IPlayable, IFretboardRenderable
{
    public override string Name => throw new NotImplementedException();
    public override string Describe() => throw new NotImplementedException();
    public IReadOnlyList<int> GetMidiNotes() => throw new NotImplementedException();
    public IReadOnlySet<int> GetPitchClasses() => throw new NotImplementedException();
}
