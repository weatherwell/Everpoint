using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Everpoint.App.Controls;

/// <summary>
/// Alternative sections in one place: only the chosen one is seen, fading in, and the panel is as tall as that one.
/// The last child is a row shared by them, placed right under the chosen section.
/// </summary>
public sealed class SectionPanel : Panel
{
    public static readonly AttachedProperty<bool> IsChosenProperty =
        AvaloniaProperty.RegisterAttached<SectionPanel, Control, bool>("IsChosen");

    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<SectionPanel, double>(nameof(Spacing), 8);

    static SectionPanel()
    {
        AffectsMeasure<SectionPanel>(SpacingProperty);
        IsChosenProperty.Changed.AddClassHandler<Control>((c, _) =>
        {
            Show(c);
            if (GetIsChosen(c)) Motion.FadeIn(c);
            (c.Parent as SectionPanel)?.InvalidateMeasure();
        });
    }

    public double Spacing { get => GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    public static bool GetIsChosen(Control c) => c.GetValue(IsChosenProperty);
    public static void SetIsChosen(Control c, bool value) => c.SetValue(IsChosenProperty, value);

    private Control? SharedRow => Children.Count > 0 ? Children[^1] : null;

    /// <summary>Hidden without leaving the layout: not seen, clicked or reached with Tab.</summary>
    private static void Show(Control c)
    {
        var chosen = GetIsChosen(c);
        c.Opacity = chosen ? 1 : 0;
        c.IsHitTestVisible = chosen;
        KeyboardNavigation.SetTabNavigation(c, chosen ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.None);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            Show(child);
            child.Measure(availableSize.WithHeight(double.PositiveInfinity));
            width = Math.Max(width, child.DesiredSize.Width);
            if (GetIsChosen(child)) height += child.DesiredSize.Height;
        }
        return new Size(width, height + Spacing);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double below = 0;
        foreach (var child in Children)
        {
            if (child == SharedRow) continue;
            child.Arrange(new Rect(0, 0, finalSize.Width, child.DesiredSize.Height));
            if (GetIsChosen(child)) below = child.DesiredSize.Height + Spacing;
        }
        SharedRow?.Arrange(new Rect(0, below, finalSize.Width, SharedRow.DesiredSize.Height));
        return finalSize;
    }
}

/// <summary>
/// Takes the height it is given and (when <see cref="IsActive"/>) asks for no more than <see cref="Floor"/>: a longer
/// text inside can't push its neighbours taller, so nothing moves while notes and scales are tried out.
/// </summary>
public sealed class FollowHeight : Decorator
{
    public static readonly StyledProperty<bool> IsActiveProperty = AvaloniaProperty.Register<FollowHeight, bool>(nameof(IsActive));

    /// <summary>False when it stands alone in its row: there is no height to follow, so it takes its own, active or not.</summary>
    public static readonly StyledProperty<bool> HasNeighbourProperty =
        AvaloniaProperty.Register<FollowHeight, bool>(nameof(HasNeighbour), true);

    /// <summary>The height it needs at least, whatever stands beside it.</summary>
    public double Floor { get; set; }

    static FollowHeight() => AffectsMeasure<FollowHeight>(IsActiveProperty, HasNeighbourProperty);

    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    public bool HasNeighbour { get => GetValue(HasNeighbourProperty); set => SetValue(HasNeighbourProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return IsActive && HasNeighbour ? size.WithHeight(Floor) : size;
    }
}
