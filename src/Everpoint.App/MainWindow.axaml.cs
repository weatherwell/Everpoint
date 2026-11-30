using Avalonia.Controls;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;

namespace Everpoint.App;

public partial class MainWindow : Window
{
    private readonly SoundService _sound = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(_sound);
        Closed += (_, _) => _sound.Dispose();
    }
}
