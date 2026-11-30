using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.ViewModels;

namespace Everpoint.App.Views;

public partial class SaveDialog : Window
{
    public SaveDialog() => InitializeComponent();

    public SaveDialog(string suggested) : this()
    {
        DataContext = new SaveDialogViewModel(suggested);
        Opened += (_, _) =>
        {
            TitleBox.Focus();
            TitleBox.SelectAll();
        };
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SaveDialogViewModel { CanSave: true } vm) Close(vm.Title.Trim());
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
