using Everpoint.Core.Model;

namespace Everpoint.Core.Contracts;

/// <summary>Ability "can be shown on the fretboard".</summary>
public interface IFretboardRenderable
{
    IReadOnlyList<FretPosition> GetPositions(Fretboard board);
}
