using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Everpoint.App.Controls;

/// <summary>
/// A few paragraphs of lightly marked-up text: a line starting with "# " is a heading, "## " a smaller one, **…** is bold,
/// an empty line is a gap between groups of paragraphs. "![name]" is a photo from the assets; the lines right after it
/// that start with "+ " (green) or "- " (red) say what is right or wrong in it. Photos in a row stand side by side.
/// </summary>
public sealed class MarkupText : StackPanel
{
    public static readonly StyledProperty<string?> MarkupProperty =
        AvaloniaProperty.Register<MarkupText, string?>(nameof(Markup));

    public string? Markup { get => GetValue(MarkupProperty); set => SetValue(MarkupProperty, value); }

    static MarkupText() => MarkupProperty.Changed.AddClassHandler<MarkupText>((t, _) => t.Rebuild());

    private static readonly IBrush Good = new SolidColorBrush(Color.Parse("#6FDC8C")), Bad = new SolidColorBrush(Color.Parse("#FF7A7A"));

    private static StackPanel Figure(string name)
    {
        using var file = AssetLoader.Open(new Uri($"avares://Everpoint.App/Assets/{name}.jpg"));
        return new StackPanel
        {
            Children =
            {
                new Border
                {
                    CornerRadius = new CornerRadius(14), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 8),
                    Child = new Image { Source = new Bitmap(file), Stretch = Stretch.Uniform },
                },
            },
        };
    }

    private static Control Point(bool good, string text)
    {
        var brush = good ? Good : Bad;
        var sign = new TextBlock { Text = good ? "+" : "−", FontSize = 15, LineHeight = 22, FontWeight = FontWeight.Bold, Foreground = brush, Width = 18 };
        DockPanel.SetDock(sign, Dock.Left);
        return new DockPanel
        {
            Margin = new Thickness(0, 4, 0, 0),
            Children = { sign, new TextBlock { Text = text, FontSize = 15, LineHeight = 22, TextWrapping = TextWrapping.Wrap, Foreground = brush } },
        };
    }

    private void Rebuild()
    {
        Children.Clear();
        var gap = false;
        StackPanel? figure = null;
        foreach (var raw in (Markup ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) { gap = true; continue; }
            var top = Children.Count == 0 ? 0 : gap ? 18 : 6;
            gap = false;
            if (line.StartsWith("![") && line.EndsWith(']'))
            {
                figure = Figure(line[2..^1]);
                if (Children.LastOrDefault() is not FigureRow row) Children.Add(row = new FigureRow { Margin = new Thickness(0, top, 0, 0) });
                row.Children.Add(figure);
                continue;
            }
            if (figure is not null && (line.StartsWith("+ ") || line.StartsWith("- ")))
            {
                figure.Children.Add(Point(line[0] == '+', line[2..]));
                continue;
            }
            figure = null;
            if (line.StartsWith("# "))
            {
                Children.Add(new TextBlock
                {
                    Text = line[2..], FontSize = 26, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, top, 0, 6), TextWrapping = TextWrapping.Wrap,
                });
                continue;
            }
            if (line.StartsWith("## "))
            {
                Children.Add(new TextBlock
                {
                    Text = line[3..], FontSize = 19, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, top + 6, 0, 2), TextWrapping = TextWrapping.Wrap,
                });
                continue;
            }
            var block = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 24, Margin = new Thickness(0, top, 0, 0),
                Opacity = 0.92,
            };
            var parts = line.Split("**");
            for (var i = 0; i < parts.Length; i++)
                if (parts[i].Length > 0)
                    block.Inlines!.Add(new Run(parts[i]) { FontWeight = i % 2 == 1 ? FontWeight.Bold : FontWeight.Normal });
            Children.Add(block);
        }
    }
}
