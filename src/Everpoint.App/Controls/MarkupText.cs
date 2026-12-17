using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Everpoint.App.Controls;

/// <summary>
/// A few paragraphs of lightly marked-up text: a line starting with "# " is a heading, "## " a smaller one, **…** is bold,
/// an empty line is a gap between groups of paragraphs.
/// </summary>
public sealed class MarkupText : StackPanel
{
    public static readonly StyledProperty<string?> MarkupProperty =
        AvaloniaProperty.Register<MarkupText, string?>(nameof(Markup));

    public string? Markup { get => GetValue(MarkupProperty); set => SetValue(MarkupProperty, value); }

    static MarkupText() => MarkupProperty.Changed.AddClassHandler<MarkupText>((t, _) => t.Rebuild());

    private void Rebuild()
    {
        Children.Clear();
        var gap = false;
        foreach (var raw in (Markup ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) { gap = true; continue; }
            var top = Children.Count == 0 ? 0 : gap ? 18 : 6;
            gap = false;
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
