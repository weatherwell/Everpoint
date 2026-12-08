using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.ViewModels;

namespace Everpoint.App.Views;

public partial class LibraryWindow : Window
{
    public LibraryWindow() => InitializeComponent();

    public LibraryWindow(LibraryViewModel vm) : this()
    {
        DataContext = vm;
        if (!vm.IsSaving) return;
        Title = Localization.Strings.Save_Title;
        Opened += (_, _) =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        };
    }

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel { IsSaving: false, Selected: { } selected }) Close(selected.Item);
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel { IsSaving: true, CanSave: true } vm) Close(vm.Title.Trim());
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(null);
}
