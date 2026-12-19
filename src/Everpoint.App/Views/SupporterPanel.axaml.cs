using Avalonia.Interactivity;
using Everpoint.App.Controls;
using Everpoint.App.Localization;

namespace Everpoint.App.Views;

/// <summary>"You're an early supporter": shown once, on the day the number is given.</summary>
public partial class SupporterPanel : DialogPanel
{
    public SupporterPanel() => InitializeComponent();

    public SupporterPanel(int number) : this() => Message.Text = string.Format(Strings.Supporter_Text, number);

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);
}
