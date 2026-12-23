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
/// that start with "+ " (green) or "- " (red) say what is right or wrong in it. Where there is room the photos stand in a
/// column to the right of the text, one under the other; otherwise they come after it, side by side while they fit.
/// </summary>
public sealed class MarkupText : Panel
{
    /// <summary>The widest the text gets: longer lines are hard to read.</summary>
    private const double TextWidth = 860, Gap = 36, SideMin = 300, SideMax = 440;

    private readonly StackPanel _text = new();
    private readonly StackPanel _figures = new() { Margin = new Thickness(0, 18, 0, 0), Spacing = 12 };
    private bool _beside;

    public MarkupText() => Children.AddRange([_text, _figures]);

    /// <summary>The photos go to the right when the text keeps at least this much beside them.</summary>
    private static bool Beside(double width) => width - Gap - SideMin >= 560;

    private double SideWidth(double width) => Math.Clamp(width * 0.36, SideMin, Math.Min(SideMax, width - Gap - 560));

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? TextWidth : available.Width;
        _beside = _figures.Children.Count > 0 && Beside(width);
        _figures.Margin = new Thickness(0, _beside ? 8 : 18, 0, 0);
        if (_beside)
        {
            var side = SideWidth(width);
            _text.Measure(new Size(Math.Min(TextWidth, width - Gap - side), double.PositiveInfinity));
            _figures.Measure(new Size(side, double.PositiveInfinity));
            return new Size(width, Math.Max(_text.DesiredSize.Height, _figures.DesiredSize.Height));
        }
        _text.Measure(new Size(Math.Min(TextWidth, width), double.PositiveInfinity));
        _figures.Measure(new Size(Math.Min(TextWidth, width), double.PositiveInfinity));
        return new Size(width, _text.DesiredSize.Height + (_figures.Children.Count > 0 ? _figures.DesiredSize.Height : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (_beside)
        {
            var side = SideWidth(final.Width);
            var textWidth = Math.Min(TextWidth, final.Width - Gap - side);
            _text.Arrange(new Rect(0, 0, textWidth, _text.DesiredSize.Height));
            _figures.Arrange(new Rect(textWidth + Gap, 0, side, _figures.DesiredSize.Height));
        }
        else
        {
            var width = Math.Min(TextWidth, final.Width);
            _text.Arrange(new Rect(0, 0, width, _text.DesiredSize.Height));
            _figures.Arrange(new Rect(0, _text.DesiredSize.Height, width, _figures.DesiredSize.Height));
        }
        return final;
    }

    public static readonly StyledProperty<string?> MarkupProperty =
        AvaloniaProperty.Register<MarkupText, string?>(nameof(Markup));

    public string? Markup { get => GetValue(MarkupProperty); set => SetValue(MarkupProperty, value); }

    static MarkupText() => MarkupProperty.Changed.AddClassHandler<MarkupText>((t, _) => t.Rebuild());

    // the background's colours: the main heading runs pink into violet into blue, a smaller one has a short bar of
    // the same light beside it, bold words are a cool light blue so they stand out without shouting
    private static readonly IBrush Title = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#FFFFFF"), 0), new GradientStop(Color.Parse("#F2C4F0"), 0.45), new GradientStop(Color.Parse("#B9B4FF"), 1) },
    };

    private static readonly IBrush Bar = ColorTheme.Track(new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#D07AD8"), 0), new GradientStop(Color.Parse("#6C7BFF"), 1) },
    });

    private static readonly IBrush Accent = new SolidColorBrush(Color.Parse("#D6E0FF"));

    private static readonly IBrush Good = new SolidColorBrush(Color.Parse("#6FDC8C")), Bad = new SolidColorBrush(Color.Parse("#FF7A7A"));

    private static StackPanel Figure(string name)
    {
        // "video:name": the clip clips/name.mp4 next to the page, its first frame name.jpg in the assets
        var clip = name.StartsWith("video:");
        if (clip) name = name[6..];
        using var file = AssetLoader.Open(new Uri($"avares://Everpoint.App/Assets/{name}.jpg"));
        return new StackPanel
        {
            Children =
            {
                new Border
                {
                    CornerRadius = new CornerRadius(14), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 8),
                    Child = clip ? new ClipView($"clips/{name}.mp4", new Bitmap(file)) : new Image { Source = new Bitmap(file), Stretch = Stretch.Uniform },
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

    /// <summary>A paragraph: **…** is bold, in the accent colour.</summary>
    private static TextBlock Inline(string line, double size, double height, double opacity)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = size, LineHeight = height, Opacity = opacity };
        var parts = line.Split("**");
        for (var i = 0; i < parts.Length; i++)
            if (parts[i].Length > 0)
                block.Inlines!.Add(i % 2 == 1
                    ? new Run(parts[i]) { FontWeight = FontWeight.SemiBold, Foreground = Accent }
                    : new Run(parts[i]));
        return block;
    }

    private void Rebuild()
    {
        _text.Children.Clear();
        _figures.Children.Clear();
        var Children = _text.Children; // the text; the photos go to their own column
        var gap = false;
        var lead = false;
        var inRow = false;
        StackPanel? figure = null;
        foreach (var raw in (Markup ?? "").Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) { gap = true; inRow = false; continue; }
            var top = Children.Count == 0 ? 0 : 14; // every paragraph the same distance apart: one layout all through
            gap = false;
            if (line.StartsWith("!>[") && line.EndsWith(']'))
            {
                // a figure in the text itself, where the text says it is shown (an exercise to watch right there)
                figure = Figure(line[3..^1]);
                figure.MaxWidth = 520;
                figure.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
                figure.Margin = new Thickness(0, top + 6, 0, 0);
                Children.Add(figure);
                inRow = false;
                lead = false;
                continue;
            }
            if (line.StartsWith("![") && line.EndsWith(']'))
            {
                // photos one right after another stand in a row; an empty line or text starts a new row
                if (!inRow) _figures.Children.Add(new FigureRow());
                figure = Figure(line[2..^1]);
                ((FigureRow)_figures.Children[^1]).Children.Add(figure);
                inRow = true;
                continue;
            }
            if (figure is not null && (line.StartsWith("+ ") || line.StartsWith("- ")))
            {
                figure.Children.Add(Point(line[0] == '+', line[2..]));
                continue;
            }
            if (figure is not null && (line.StartsWith("~+ ") || line.StartsWith("~- ")))
            {
                // a caption that says right or wrong: in the colour of the pluses or the minuses
                figure.Children.Add(new TextBlock
                {
                    Text = line[3..], FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = line[1] == '+' ? Good : Bad,
                    Margin = new Thickness(2, 0, 0, 0), TextWrapping = TextWrapping.Wrap,
                });
                continue;
            }
            if (figure is not null && line.StartsWith("~ "))
            {
                // a plain caption: what the photo or the clip is
                figure.Children.Add(new TextBlock { Text = line[2..], FontSize = 13, Opacity = 0.7, Margin = new Thickness(2, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
                continue;
            }
            figure = null;
            inRow = false;
            if (line.StartsWith("# "))
            {
                Children.Add(new TextBlock
                {
                    Text = line[2..], FontSize = 28, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, top, 0, 8), TextWrapping = TextWrapping.Wrap,
                    Foreground = Title,
                });
                lead = true;
                continue;
            }
            if (line.StartsWith("## "))
            {
                var bar = new Border { Width = 3, CornerRadius = new CornerRadius(2), Background = Bar, Margin = new Thickness(0, 3, 12, 3) };
                DockPanel.SetDock(bar, Dock.Left);
                Children.Add(new DockPanel
                {
                    Margin = new Thickness(0, top + 14, 0, 4),
                    Children = { bar, new TextBlock { Text = line[3..], FontSize = 19, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap } },
                });
                continue;
            }
            // "1. ": a step, its number in a small round badge of the headings' light
            if (System.Text.RegularExpressions.Regex.Match(line, @"^(\d+)\. (.*)$") is { Success: true } step)
            {
                var badge = new Border
                {
                    Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Bar, Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
                    Child = new TextBlock
                    {
                        Text = step.Groups[1].Value, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    },
                };
                DockPanel.SetDock(badge, Dock.Left);
                Children.Add(new DockPanel
                {
                    Margin = new Thickness(0, Math.Min(top, 10), 0, 0),
                    Children = { badge, Inline(step.Groups[2].Value, 15.5, 25, 0.92) },
                });
                lead = false;
                continue;
            }
            // the first paragraph under the main heading is a touch larger: it says what the topic is about
            var block = Inline(line, 15.5, 25, 0.92);
            block.Margin = new Thickness(0, top, 0, 0);
            lead = false;
            Children.Add(block);
        }
    }
}
