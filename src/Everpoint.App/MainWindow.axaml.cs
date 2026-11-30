using Avalonia.Controls;
using Everpoint.App.ViewModels;

namespace Everpoint.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }
}
