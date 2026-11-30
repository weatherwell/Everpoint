using Avalonia.Controls;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Storage;

namespace Everpoint.App;

public partial class MainWindow : Window
{
    private readonly SoundService _sound = new();

    public MainWindow()
    {
        InitializeComponent();
        var repository = new JsonElementRepository(JsonElementRepository.DefaultPath);
        var vm = new MainViewModel(_sound, repository);
        vm.AttachDialogs(new DialogService(this, repository));
        DataContext = vm;
        Closed += (_, _) => _sound.Dispose();
    }
}
