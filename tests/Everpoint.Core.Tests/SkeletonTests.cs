using Everpoint.Core.Abstractions;
using Everpoint.Core.Elements;

namespace Everpoint.Core.Tests;

public class SkeletonTests
{
    [Theory]
    [InlineData(typeof(Note))]
    [InlineData(typeof(Interval))]
    [InlineData(typeof(Chord))]
    [InlineData(typeof(Scale))]
    public void Elements_derive_from_MusicElement_and_implement_interfaces(Type t)
    {
        Assert.True(typeof(MusicElement).IsAssignableFrom(t));
        Assert.True(typeof(IPlayable).IsAssignableFrom(t));
        Assert.True(typeof(IFretboardRenderable).IsAssignableFrom(t));
    }
}
