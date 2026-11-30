using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Everpoint.App.Controls;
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

        // Real neck picture with measured frets; without it a dark neck is drawn with the same number of frets.
        if (AssetLoader.Exists(NeckArtwork.Image))
        {
            Board.NeckImage = new Bitmap(AssetLoader.Open(NeckArtwork.Image));
            Board.Geometry = NeckArtwork.Geometry;
            Board.VerticalStretch = NeckArtwork.VerticalStretch;
        }
        else
        {
            Board.Geometry = NeckGeometry.Procedural(vm.Board.FretCount);
        }

        Closed += (_, _) => _sound.Dispose();
    }
}
