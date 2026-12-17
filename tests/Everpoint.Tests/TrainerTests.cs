using Everpoint.App.Localization;
using Everpoint.App.ViewModels;

namespace Everpoint.Tests;

public class TrainerTests
{
    private static MainViewModel Piece()
    {
        var vm = new MainViewModel();
        vm.OpenStartPiece();
        return vm;
    }

    [Fact]
    public void The_loop_gets_faster_every_few_times_round_up_to_the_goal()
    {
        var vm = Piece();
        vm.SpeedPercent = 80;
        vm.IsSpeedTrainer = true;
        Assert.True(vm.IsLooping);
        Assert.Equal(string.Format(Strings.Trainer_Status, 80, 100, 1, 2), vm.Status);

        vm.OnLoopPassed();
        Assert.Equal(80, vm.SpeedPercent);
        vm.OnLoopPassed();
        Assert.Equal(85, vm.SpeedPercent);

        vm.SelectedTrainerEvery = vm.TrainerEveries[0];
        vm.SelectedTrainerStep = vm.TrainerSteps[1];
        vm.OnLoopPassed();
        Assert.Equal(95, vm.SpeedPercent);
        vm.OnLoopPassed();
        Assert.Equal(100, vm.SpeedPercent); // never past the goal
        Assert.False(vm.IsSpeedTrainer);
        Assert.Equal(string.Format(Strings.Trainer_Done, 100), vm.Status);
        vm.OnLoopPassed();
        Assert.Equal(100, vm.SpeedPercent);
        Assert.True(vm.IsLooping); // plays on at the goal
    }

    [Fact]
    public void A_goal_already_reached_starts_lower_and_the_loop_off_stops_it()
    {
        var vm = Piece();
        vm.IsSpeedTrainer = true;
        Assert.Equal(70, vm.SpeedPercent);
        vm.IsLooping = false;
        Assert.False(vm.IsSpeedTrainer);
        Assert.Equal("", vm.Status);

        var empty = new MainViewModel();
        empty.ClearPhraseCommand.Execute(null);
        empty.IsSpeedTrainer = true;
        Assert.False(empty.IsSpeedTrainer);
    }
}
