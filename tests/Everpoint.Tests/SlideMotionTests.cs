using Everpoint.App.Controls;

namespace Everpoint.Tests;

public class SlideMotionTests
{
    [Fact]
    public void A_slid_into_dot_flies_from_the_fret_before_and_the_old_dot_goes_at_once()
    {
        var motion = new DotMotion();
        motion.Update([new FretDot(1, 5, "D", 1)], 0, animate: false);
        motion.Update([new FretDot(1, 7, "E", 2, SlideFrom: 5)], 1);
        var dot = motion.At(1, 7)!;
        Assert.Null(motion.At(1, 5));
        Assert.Equal(5, dot.FlyFrom);
        Assert.Equal(1, dot.Level(1.0));                             // in full colour all the way
        Assert.True(dot.Flown(1.03) is > 0 and < 1);
        Assert.Equal(1, dot.Flown(1 + DotMotion.Flight));
        Assert.False(motion.IsMoving(1.5));
    }
}
