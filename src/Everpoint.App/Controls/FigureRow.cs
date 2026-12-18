using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Everpoint.App.Controls;

/// <summary>Photos with their captions: side by side to compare them, one under the other where that gets too small.</summary>
public sealed class FigureRow : Panel
{
    private const double NarrowestFigure = 260, NarrowestPhoto = 90;

    /// <summary>A photo with what is right or wrong in it needs room for the words; photos alone can be small and close.</summary>
    private bool Captioned => Children.OfType<Panel>().Any(c => c.Children.Count > 1);

    private double Gap => Captioned ? 20 : 10;

    private (int Columns, double Width) Fit(double width)
    {
        var narrowest = Captioned ? NarrowestFigure : NarrowestPhoto;
        var columns = Children.Count > 1 && (width - Gap * (Children.Count - 1)) / Children.Count >= narrowest ? Children.Count : 1;
        return (columns, Math.Max(0, (width - Gap * (columns - 1)) / columns));
    }

    /// <summary>How wide each one is: photos alone in a row share it by their shapes, so they all come out as tall.</summary>
    private double[] Widths(double width)
    {
        var (columns, each) = Fit(width);
        if (columns == 1 || Captioned) return [.. Children.Select(_ => each)];
        var shapes = Children.Select(Shape).ToArray();
        var height = (width - Gap * (Children.Count - 1)) / shapes.Sum();
        return [.. shapes.Select(s => s * height)];
    }

    private static double Shape(Control figure) =>
        figure.GetVisualDescendants().OfType<Image>().FirstOrDefault()?.Source is { Size: { Height: > 0 } size } ? size.Width / size.Height : 1;

    protected override Size MeasureOverride(Size available)
    {
        var columns = Fit(available.Width).Columns;
        var widths = Widths(available.Width);
        for (var i = 0; i < Children.Count; i++) Children[i].Measure(new Size(widths[i], double.PositiveInfinity));
        var heights = Children.Select(c => c.DesiredSize.Height);
        return new Size(available.Width, columns > 1 ? heights.Max() : heights.Sum() + Gap * (Children.Count - 1));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var columns = Fit(final.Width).Columns;
        var widths = Widths(final.Width);
        double x = 0, y = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            child.Arrange(new Rect(x, y, widths[i], child.DesiredSize.Height));
            if (columns > 1) x += widths[i] + Gap;
            else y += child.DesiredSize.Height + Gap;
        }
        return final;
    }
}
