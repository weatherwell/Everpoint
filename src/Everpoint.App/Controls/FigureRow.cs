using Avalonia;
using Avalonia.Controls;

namespace Everpoint.App.Controls;

/// <summary>Photos with their captions: side by side to compare them, one under the other where that gets too small.</summary>
public sealed class FigureRow : Panel
{
    private const double Gap = 20, NarrowestFigure = 260;

    private (int Columns, double Width) Fit(double width)
    {
        var columns = Children.Count > 1 && (width - Gap * (Children.Count - 1)) / Children.Count >= NarrowestFigure ? Children.Count : 1;
        return (columns, Math.Max(0, (width - Gap * (columns - 1)) / columns));
    }

    protected override Size MeasureOverride(Size available)
    {
        var (columns, width) = Fit(available.Width);
        foreach (var child in Children) child.Measure(new Size(width, double.PositiveInfinity));
        var heights = Children.Select(c => c.DesiredSize.Height);
        return new Size(available.Width, columns > 1 ? heights.Max() : heights.Sum() + Gap * (Children.Count - 1));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (columns, width) = Fit(final.Width);
        double x = 0, y = 0;
        foreach (var child in Children)
        {
            child.Arrange(new Rect(x, y, width, child.DesiredSize.Height));
            if (columns > 1) x += width + Gap;
            else y += child.DesiredSize.Height + Gap;
        }
        return final;
    }
}
