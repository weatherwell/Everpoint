using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Everpoint.App.Controls;

/// <summary>
/// The colour themes. Everything is drawn in the classic colours (amber, pink, violet, blue); a theme names, for each
/// of those hues, the one it shows instead, keeping its transparency. The brushes are recoloured in place, so the
/// look changes at once: the app's own brushes and styles, the lights behind the glass, what the custom controls draw.
/// Neutral colours (whites, the dark glass) stay as they are.
/// </summary>
public static class ColorTheme
{
    public const string Classic = "classic";
    public const string Neon = "neon";

    /// <summary>The neon theme: the pink-blue logo's pinkish red, sea blue and turquoise.</summary>
    private static readonly Dictionary<uint, uint> NeonHues = new()
    {
        [0xFFB37A] = 0xFF4F7E, // amber (parts' gradient start) → pinkish red
        [0xFF8FB8] = 0x3AB4FF, // pink (its middle) → sea blue
        [0xBE9BFF] = 0x3DEFD2, // violet (its end) → turquoise
        [0x5B7CFF] = 0x22A8E6, // the accent blue → sea blue
        [0x7C6BFF] = 0x2FC0E8,
        [0x7391FF] = 0x4CC4FF,
        [0x455FC8] = 0x1A86B8,
        [0x6C7BFF] = 0x34B6F0,
        [0x8B6BFF] = 0x2AD0C8,
        [0xB6A8FF] = 0x9CEFE4,
        [0xC9D4FF] = 0xC2F2FF,
        [0xC98BFF] = 0x5CE4DA,
        [0x9DB4FF] = 0x8EE6FF, // the neck's glow
        [0xE0789A] = 0xFF5C8A,
        [0xFFD27A] = 0xFF8FB0,
        // the lights behind the glass
        [0x20338F] = 0x0C5A86, // the deep blue rising from the bottom → deep sea
        [0x304AC0] = 0x1A7EB8,
        [0x7A4BD8] = 0x14B8B0, // violet, top right → turquoise
        [0xD07AD8] = 0xF2407A, // pink, left → pinkish red
        [0xFF5A3C] = 0xFF3D6E, // the sunset on top → pinkish red
    };

    public static string Current { get; private set; } = Classic;

    public static event Action? Changed;

    /// <summary>The header mark in this theme's colours.</summary>
    public static Bitmap Logo => Current == Neon ? NeonLogo.Value : ClassicLogo.Value;

    private static readonly Lazy<Bitmap> ClassicLogo = new(() => Load("logo-mark.png"));
    private static readonly Lazy<Bitmap> NeonLogo = new(() => Load("logo-mark-neon.png"));
    private static Bitmap Load(string name) => new(AssetLoader.Open(new Uri($"avares://Everpoint.App/Assets/{name}")));

    /// <summary>A colour as this theme shows it.</summary>
    public static Color Map(Color c) => Map(c, Current);

    private static Color Map(Color c, string theme)
    {
        if (theme != Neon || !NeonHues.TryGetValue((uint)(c.R << 16 | c.G << 8 | c.B), out var to)) return c;
        return Color.FromArgb(c.A, (byte)(to >> 16), (byte)(to >> 8), (byte)to);
    }

    // ---- what has been recoloured, with its classic colour to go back to ----

    private static readonly ConditionalWeakTable<object, StrongBox<Color>> Originals = new();
    private static readonly ConditionalWeakTable<object, StrongBox<Color>> NeonOverrides = new();

    /// <summary>
    /// A gradient whose neon look is given stop by stop, not by the hue table: text that must stay readable (the tab's
    /// marks and part names go white to sea blue rather than red to turquoise).
    /// </summary>
    public static T Track<T>(T brush, params string[] neonStops) where T : GradientBrush
    {
        for (var i = 0; i < Math.Min(neonStops.Length, brush.GradientStops.Count); i++)
            NeonOverrides.AddOrUpdate(brush.GradientStops[i], new StrongBox<Color>(Color.Parse(neonStops[i])));
        return Track(brush);
    }

    private static Color MapStop(GradientStop stop, Color original) =>
        Current == Neon && NeonOverrides.TryGetValue(stop, out var neon) ? Color.FromArgb(original.A, neon.Value.R, neon.Value.G, neon.Value.B) : Map(original);
    private static readonly List<WeakReference<object>> Tracked = [];

    /// <summary>A brush (or a gradient's stops) recoloured with the theme from now on; the same brush back.</summary>
    public static T Track<T>(T brush) where T : IBrush
    {
        switch (brush)
        {
            case SolidColorBrush solid: Remember(solid, solid.Color); solid.Color = Map(Original(solid)); break;
            case GradientBrush gradient:
                foreach (var stop in gradient.GradientStops) { Remember(stop, stop.Color); stop.Color = MapStop(stop, Original(stop)); }
                break;
        }
        return brush;
    }

    private static void Remember(object o, Color c)
    {
        if (Originals.TryGetValue(o, out _)) return;
        Originals.Add(o, new StrongBox<Color>(c));
        Tracked.Add(new WeakReference<object>(o));
    }

    private static Color Original(object o) => Originals.TryGetValue(o, out var box) ? box.Value : default;

    private static bool Matters(Color c) => Map(c, Neon) != c;

    /// <summary>
    /// A brush that can follow the theme: a fixed (immutable) one with a themed colour comes back as a mutable copy,
    /// tracked; a mutable one is tracked as it is; null when nothing is to change.
    /// </summary>
    private static IBrush? Followable(object? value) => value switch
    {
        ImmutableSolidColorBrush fixedBrush when Matters(fixedBrush.Color) =>
            Track(new SolidColorBrush(fixedBrush.Color) { Opacity = fixedBrush.Opacity }),
        SolidColorBrush solid when Matters(Originals.TryGetValue(solid, out var o) ? o.Value : solid.Color) => Track(solid),
        GradientBrush gradient when gradient.GradientStops.Any(s => Matters(Originals.TryGetValue(s, out var o) ? o.Value : s.Color)) => Track(gradient),
        _ => null,
    };

    // ---- the app's resources and styles, before they are applied ----

    private static readonly ConditionalWeakTable<object, object> Prepared = new();

    /// <summary>
    /// The application's resources and styles, or a control's own: their themed brushes made followable. Call before
    /// the styles are applied (an applied fixed brush stays as it was).
    /// </summary>
    public static void Prepare(object owner)
    {
        if (Prepared.TryGetValue(owner, out _)) return;
        Prepared.Add(owner, owner);
        if (owner is Application application) { PrepareResources(application.Resources); PrepareStyles(application.Styles); }
        else if (owner is StyledElement element) { PrepareResources(element.Resources); PrepareStyles(element.Styles); }
    }

    private static void PrepareResources(IResourceDictionary resources)
    {
        foreach (var key in resources.Keys.ToList())
        {
            var value = resources[key];
            if (Followable(value) is { } brush && !ReferenceEquals(brush, value)) resources[key] = brush;
        }
        foreach (var merged in resources.MergedDictionaries.OfType<IResourceDictionary>()) PrepareResources(merged);
    }

    private static void PrepareStyles(IEnumerable<IStyle> styles)
    {
        foreach (var style in styles)
        {
            switch (style)
            {
                case StyleBase s:
                    foreach (var setter in s.Setters.OfType<Setter>())
                        if (Followable(setter.Value) is { } brush && !ReferenceEquals(brush, setter.Value)) setter.Value = brush;
                    PrepareResources(s.Resources);
                    PrepareStyles(s.Children);
                    break;
                case Styles group:
                    PrepareStyles(group);
                    PrepareResources(group.Resources);
                    break;
            }
        }
    }

    // ---- what is on screen ----

    private static readonly AvaloniaProperty[] BrushProperties =
    [
        Border.BackgroundProperty, Border.BorderBrushProperty, Panel.BackgroundProperty,
        TemplatedControl.BackgroundProperty, TemplatedControl.BorderBrushProperty, TemplatedControl.ForegroundProperty,
        ContentPresenter.BackgroundProperty, ContentPresenter.BorderBrushProperty, ContentPresenter.ForegroundProperty,
        TextBlock.ForegroundProperty, Shape.FillProperty, Shape.StrokeProperty,
    ];

    /// <summary>
    /// Everything under a root: brushes set right on the controls made followable, the logo in this theme, and
    /// a redraw (custom controls paint with brushes nobody watches).
    /// </summary>
    public static void Sweep(Visual root, bool redraw = false)
    {
        foreach (var visual in root.GetSelfAndVisualDescendants())
        {
            if (visual is StyledElement element && element.Styles.Count > 0) Prepare(element);
            foreach (var property in BrushProperties)
            {
                if (!IsOwner(visual, property) || !visual.IsSet(property)) continue;
                var value = visual.GetValue(property);
                if (Followable(value) is { } brush && !ReferenceEquals(brush, value)) visual.SetValue(property, brush);
            }
            if (visual is Image { Classes: var classes } image && classes.Contains("logo") && !ReferenceEquals(image.Source, Logo)) image.Source = Logo;
            if (redraw) visual.InvalidateVisual();
        }
    }

    private static bool IsOwner(Visual visual, AvaloniaProperty property) =>
        AvaloniaPropertyRegistry.Instance.IsRegistered(visual.GetType(), property);

    /// <summary>Another theme: every tracked colour from its classic one, the resources' colours, then the screen.</summary>
    public static void Apply(string theme, IEnumerable<Visual> roots)
    {
        theme = theme == Neon ? Neon : Classic;
        if (Application.Current is { } app)
        {
            Prepare(app);
            if (!Originals.TryGetValue(app, out _) && app.Resources.TryGetValue("SystemAccentColor", out var accent) && accent is Color a)
                Originals.Add(app, new StrongBox<Color>(a));
        }
        Current = theme;
        Tracked.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var weak in Tracked)
        {
            if (!weak.TryGetTarget(out var o)) continue;
            var original = Original(o);
            if (o is SolidColorBrush solid) solid.Color = Map(original);
            else if (o is GradientStop stop) stop.Color = MapStop(stop, original);
        }
        if (Application.Current is { } current && Originals.TryGetValue(current, out var accentBox))
            current.Resources["SystemAccentColor"] = Map(accentBox.Value);
        foreach (var root in roots) Sweep(root, redraw: true);
        Changed?.Invoke();
    }
}
