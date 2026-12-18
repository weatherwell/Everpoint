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

    private static string Root()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(at.FullName, "Everpoint.slnx"))) at = at.Parent!;
        return at.FullName;
    }

    [Fact]
    public void The_guide_has_its_topics_in_order_and_every_accent_is_closed()
    {
        var vm = new MainViewModel();
        Assert.All(vm.Sections, s => Assert.False(s.IsComing));
        Assert.Equal(5, vm.TechniqueTopics.Count);
        Assert.Same(vm.TechniqueTopics[0], vm.SelectedTopic);
        foreach (var topic in vm.TechniqueTopics)
        {
            vm.SelectedTopic = topic;
            Assert.StartsWith("# ", vm.TopicText);
            foreach (var photo in vm.TopicText.Split('\n').Where(l => l.StartsWith("![")))
            {
                var name = photo.Trim()[2..^1];
                if (name.StartsWith("video:"))
                {
                    name = name[6..]; // a clip: the video next to the page, its first frame in the assets
                    Assert.True(File.Exists(Path.Combine(Root(), "src/Everpoint.Browser/wwwroot/clips", name + ".mp4")), photo);
                }
                Assert.True(File.Exists(Path.Combine(Root(), "src/Everpoint.App/Assets", name + ".jpg")), photo);
            }
            Assert.All(vm.TopicText.Split('\n'), line => Assert.Equal(1, line.Split("**").Length % 2));
        }
    }
}
