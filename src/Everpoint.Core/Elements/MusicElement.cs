namespace Everpoint.Core.Elements;

/// <summary>
/// Base class for every musical element in Everpoint.
/// </summary>
public abstract class MusicElement
{
    /// <summary>Human-readable name, e.g. "C4", "Major third", "Am7".</summary>
    public abstract string Name { get; }

    /// <summary>Short description of the element.</summary>
    public abstract string Describe();

    public override string ToString() => Name;
}
