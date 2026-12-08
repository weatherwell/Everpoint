using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Everpoint.App.Views;

/// <summary>A yes / cancel question ("Overwrite …?"). Closes with true for yes.</summary>
public partial class ConfirmWindow : Window
{
    public ConfirmWindow() => InitializeComponent();

    public ConfirmWindow(string message, string yes) : this()
    {
        Message.Text = message;
        Yes.Content = yes;
    }

    private void OnYes(object? sender, RoutedEventArgs e) => Close(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
