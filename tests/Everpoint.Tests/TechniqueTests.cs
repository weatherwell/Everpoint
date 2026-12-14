using Everpoint.App.ViewModels;

namespace Everpoint.Tests;

public class TechniqueTests
{
    [Fact]
    public void Technique_covers_the_editor_and_gives_it_back_as_it_was()
    {
        var vm = new MainViewModel { ModeIndex = (int)BuildMode.Phrase };
        vm.AddStepCommand.Execute(null);
        vm.SelectedFeaturedMode = vm.TechniqueModes[0];
        Assert.True(vm.IsTechnique);
        Assert.False(vm.ShowsPhraseRows);
        Assert.False(vm.ShowsExploreSwitch);
        Assert.Same(vm.TechniqueModes[0], vm.SelectedFeaturedMode);

        vm.AddStepCommand.Execute(null); // Enter on the guide adds nothing hidden
        Assert.Single(vm.PhraseSteps);
        Assert.Contains("**", vm.TopicText);

        vm.SelectedFeaturedMode = vm.EditorModes[0];
        Assert.False(vm.IsTechnique);
        Assert.True(vm.ShowsPhraseRows);
        Assert.Single(vm.PhraseSteps);
    }
}
