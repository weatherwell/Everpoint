using Everpoint.App.Controls;

namespace Everpoint.Tests;

/// <summary>Dots fade in and out on the neck, and a fast run still shows one clear dot at a time.</summary>
public class DotMotionTests
{
    private static FretDot Dot(int fret, bool ghost = false, int degree = 1) => new(0, fret, "A", degree, ghost);

    [Fact]
    public void A_slow_note_fades_in_while_the_one_before_fades_out()
    {
        var motion = new DotMotion();
        motion.Update([Dot(5)], 0, animate: false);
        Assert.Equal(1, motion.At(0, 5)!.Level(0));

        motion.Update([Dot(7)], 1);
        Assert.InRange(motion.At(0, 7)!.Level(1), 0.2, 0.5); // there at once, half lit
        Assert.InRange(motion.At(0, 5)!.Level(1.03), 0.05, 0.8);
        Assert.Equal(1, motion.At(0, 7)!.Level(1 + DotMotion.In));
        motion.Tidy(1 + DotMotion.Out);
        Assert.Null(motion.At(0, 5));
        Assert.False(motion.IsMoving(1 + DotMotion.In));
    }

    [Theory]
    [InlineData(0.125)] // sixteenths at 120
    [InlineData(0.083)] // at 180
    [InlineData(0.06)]  // sextuplets at 166
    public void In_a_fast_run_only_one_dot_is_left_by_the_middle_of_each_note(double step)
    {
        var motion = new DotMotion();
        var now = 0.0;
        for (var i = 1; i < 20; i++, now += step)
        {
            motion.Update([Dot(i)], now);
            if (i < 3) continue;
            motion.Tidy(now + step / 2);
            Assert.Equal(i, Assert.Single(motion.Dots).Dot.Fret);
            Assert.Equal(1, motion.At(0, i)!.Level(now + step / 2));
        }
    }

    [Fact]
    public void The_same_note_again_stays_as_it_is()
    {
        var motion = new DotMotion();
        motion.Update([Dot(5)], 0);
        Assert.Equal(0, motion.Update([Dot(5)], 1));
        Assert.Equal(1, motion.At(0, 5)!.Level(1));
    }

    [Fact]
    public void One_change_told_in_two_steps_still_fades()
    {
        var motion = new DotMotion();
        motion.Update([Dot(5)], 0, animate: false);
        motion.Update([], 1);
        motion.Update([Dot(7)], 1.001);
        Assert.True(motion.At(0, 7)!.Level(1.001) < 0.5);
        Assert.True(motion.IsMoving(1.05));
    }

    [Fact]
    public void A_faint_dot_brightens_from_where_it_is_and_a_leaving_one_can_come_back()
    {
        var motion = new DotMotion();
        motion.Update([Dot(5, ghost: true)], 0, animate: false);
        motion.Update([Dot(5)], 1);
        Assert.InRange(motion.At(0, 5)!.Level(1), DotMotion.Ghost, 0.7);
        motion.Update([], 2);
        motion.Update([Dot(5)], 2.03);
        var back = motion.At(0, 5)!;
        Assert.False(back.IsLeaving);
        Assert.Equal(1, back.Level(3));
        Assert.Single(motion.Dots);
    }
}
