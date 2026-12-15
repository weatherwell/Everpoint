using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Everpoint.App.Controls;
using Everpoint.App.Localization;

namespace Everpoint.App.Views;

/// <summary>Export in the browser: one button per format; answers with the format ("wav", "mid", "gp", "txt") or null.</summary>
public partial class ExportPanel : DialogPanel
{
    public ExportPanel() => InitializeComponent();

    public ExportPanel(string name, IReadOnlyList<string> formats) : this()
    {
        DialogTitle = Strings.Export_Title;
        FileName.Text = name;
        foreach (var format in formats)
        {
            var button = new Button
            {
                Content = Label(format),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            if (format == formats[0]) button.Classes.Add("primary");
            button.Click += (_, _) => Close(format);
            Formats.Children.Add(button);
        }
    }

    public static string Label(string format) => format switch
    {
        "wav" => Strings.Export_Wav,
        "mid" => Strings.Export_Midi,
        "gp" => Strings.Export_GuitarPro,
        _ => Strings.Export_Text,
    };

    public override void OnShown() => (Formats.Children.FirstOrDefault() as Button)?.Focus();

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
