using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.ViewModels;

namespace Everpoint.App.Views;

public partial class LibraryWindow : Window
{
    public LibraryWindow() => InitializeComponent();

    public LibraryWindow(LibraryViewModel vm) : this() => DataContext = vm;

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel { Selected: { } selected }) Close(selected.Item);
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(null);
}
