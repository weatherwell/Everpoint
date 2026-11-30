using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Storage;

namespace Everpoint.App;

public partial class MainWindow : Window
{
    /// <summary>Drop a dark fretboard picture (no strings) here and it replaces the drawn neck. See docs/fretboard-art.md.</summary>
    private static readonly Uri NeckArt = new("avares://Everpoint.App/Assets/fretboard.png");

    private readonly SoundService _sound = new();

    public MainWindow()
    {
        InitializeComponent();
        var repository = new JsonElementRepository(JsonElementRepository.DefaultPath);
        var vm = new MainViewModel(_sound, repository);
        vm.AttachDialogs(new DialogService(this, repository));
        DataContext = vm;

        if (AssetLoader.Exists(NeckArt))
            Board.NeckImage = new Bitmap(AssetLoader.Open(NeckArt));

        Closed += (_, _) => _sound.Dispose();
    }
}
