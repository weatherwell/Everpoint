using Everpoint.App.Controls;
using Avalonia.Interactivity;

namespace Everpoint.App.Views;

/// <summary>A yes / cancel question ("Overwrite …?"). Closes with true for yes.</summary>
public partial class ConfirmPanel : DialogPanel
{
    public ConfirmPanel() => InitializeComponent();

    public ConfirmPanel(string message, string yes) : this()
    {
        DialogTitle = Localization.Strings.Save_Title;
        Message.Text = message;
        Yes.Content = yes;
    }

    private void OnYes(object? sender, RoutedEventArgs e) => Close(true);
    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
