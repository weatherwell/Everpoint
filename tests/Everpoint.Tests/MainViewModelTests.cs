using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

/// <summary>UI logic without a window: the view model is plain C#.</summary>
public class MainViewModelTests
{
    private sealed class MemoryRepository : IElementRepository
    {
        public List<SavedConstruction> Items { get; } = [];
        public IReadOnlyList<SavedConstruction> LoadAll() => Items;
        public void Save(SavedConstruction item) => Items.Add(item);
        public void Delete(Guid id) => Items.RemoveAll(i => i.Id == id);
    }

    private sealed class FakeDialogs(string? title, SavedConstruction? toOpen) : IDialogService
    {
        public Task<string?> AskTitleAsync(string suggested) => Task.FromResult(title);
        public Task<SavedConstruction?> ShowLibraryAsync() => Task.FromResult(toOpen);
    }

    [Fact]
    public void Starts_with_A_minor_and_dots_on_the_board()
    {
        var vm = new MainViewModel();
        Assert.Equal("Am", vm.Title);
        Assert.NotEmpty(vm.Dots);
        Assert.Single(vm.Notes, n => n.IsSelected);
    }

    [Fact]
    public void Root_button_changes_the_construction()
    {
        var vm = new MainViewModel();
        vm.SelectRootCommand.Execute(0);
        Assert.Equal("Cm", vm.Title);
    }

    [Fact]
    public void Clicking_a_fret_selects_that_note()
    {
        var vm = new MainViewModel();
        vm.FretClickedCommand.Execute((0, 3)); // low E string, 3rd fret = G
        Assert.Equal("Gm", vm.Title);
    }

    [Fact]
    public void Incompatible_chip_is_switched_back_and_explained()
    {
        var vm = new MainViewModel();
        vm.Extensions.Single(e => e.Extension == ChordExtension.Seventh).IsChecked = true;
        var maj7 = vm.Extensions.Single(e => e.Extension == ChordExtension.MajorSeventh);

        maj7.IsChecked = true;

        Assert.False(maj7.IsChecked);
        Assert.Equal("Am7", vm.Title);
        Assert.Contains("can't be combined", vm.Status);
    }

    [Fact]
    public void Degree_labels_can_be_switched_on()
    {
        var vm = new MainViewModel();
        vm.ShowDegrees = true;
        Assert.Contains(vm.Dots, d => d.Label == "♭3");
    }

    [Fact]
    public void Save_puts_the_current_element_into_the_library()
    {
        var repo = new MemoryRepository();
        var vm = new MainViewModel(repository: repo);
        vm.AttachDialogs(new FakeDialogs("My chord", null));

        vm.SaveCommand.Execute(null);

        var saved = Assert.Single(repo.Items);
        Assert.Equal("My chord", saved.Title);
        Assert.Equal("Am", saved.Element.Name);
    }

    [Fact]
    public void Opening_from_the_library_switches_tab_and_pickers()
    {
        var item = new SavedConstruction("Solo", new Scale(4, ScaleType.Blues));
        var vm = new MainViewModel(repository: new MemoryRepository());
        vm.AttachDialogs(new FakeDialogs(null, item));

        vm.LibraryCommand.Execute(null);

        Assert.Equal((int)BuildMode.Scale, vm.ModeIndex);
        Assert.Equal(ScaleType.Blues, vm.SelectedScale.Value);
        Assert.Equal("E blues", vm.Title);
    }
}
