using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Everpoint.App.Controls;

namespace Everpoint.App.Services;

/// <summary>Where dialogs appear: a window of their own (desktop) or a card over the page (browser).</summary>
public interface IDialogHost
{
    /// <summary>Shows the panel until it finishes; returns its answer (null = cancelled).</summary>
    Task<object?> ShowAsync(DialogPanel panel);

    /// <summary>The top level the file pickers belong to.</summary>
    TopLevel? TopLevel { get; }
}

/// <summary>Desktop: each dialog is a modal window over the main one.</summary>
public sealed class WindowDialogHost(Window owner) : IDialogHost
{
    public TopLevel? TopLevel => owner;

    public async Task<object?> ShowAsync(DialogPanel panel)
    {
        var fixedHeight = !double.IsNaN(panel.DialogHeight);
        var window = new Window
        {
            Title = panel.DialogTitle,
            Content = panel,
            Width = panel.DialogWidth,
            Background = Application.Current?.FindResource("DialogBrush") as IBrush,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = fixedHeight,
            SizeToContent = fixedHeight ? SizeToContent.Manual : SizeToContent.Height,
        };
        if (fixedHeight)
        {
            window.Height = panel.DialogHeight;
            window.MinWidth = Math.Min(420, panel.DialogWidth);
            window.MinHeight = 300;
        }
        object? result = null;
        panel.Finished += answer =>
        {
            result = answer;
            window.Close();
        };
        window.Opened += (_, _) =>
        {
            Motion.FadeIn(panel);
            panel.OnShown();
        };
        await window.ShowDialog(owner);
        return result;
    }
}

/// <summary>Browser: there are no windows, so the dialog is a card over the dimmed page (Esc cancels).</summary>
/// <param name="beforeShow">Closes what floats over the page (the settings menu), which would cover the dialog.</param>
public sealed class OverlayDialogHost(Panel layer, Control page, Action? beforeShow = null) : IDialogHost
{
    public TopLevel? TopLevel => TopLevel.GetTopLevel(layer);

    public Task<object?> ShowAsync(DialogPanel panel)
    {
        beforeShow?.Invoke();
        var done = new TaskCompletionSource<object?>();
        // the page's shortcuts (Space plays, Enter adds a step) would fire under the dialog: put them aside meanwhile
        var shortcuts = page.KeyBindings.ToList();
        page.KeyBindings.Clear();

        var title = new TextBlock
        {
            Text = panel.DialogTitle,
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(22, 20, 22, 0),
        };
        Grid.SetRow(panel, 1);
        var card = new Border
        {
            Width = panel.DialogWidth,
            Height = panel.DialogHeight,
            MaxWidth = Math.Max(280, page.Bounds.Width - 24), // a phone: nearly the whole width
            MaxHeight = Math.Max(240, page.Bounds.Height - 48),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "dialog" },
            ClipToBounds = true,
            Child = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { title, panel } },
        };
        var dim = new Border { Background = new SolidColorBrush(Color.Parse("#99000000")) };
        dim.PointerPressed += (_, e) => e.Handled = true; // the page underneath can't be clicked
        layer.Children.Add(dim);
        layer.Children.Add(card);
        layer.IsVisible = true;
        Motion.Open(card, dim);

        var finishing = false;
        async void Finish(object? answer)
        {
            if (finishing) return;
            finishing = true;
            layer.KeyDown -= OnKey;
            card.IsHitTestVisible = false;
            await Motion.CloseAsync(card, dim);
            layer.Children.Remove(card);
            layer.Children.Remove(dim);
            card.Child = null;
            layer.IsVisible = layer.Children.Count > 0;
            if (!layer.IsVisible)
            {
                page.KeyBindings.AddRange(shortcuts);
                page.Focusable = true;
                page.Focus(NavigationMethod.Pointer); // or the keys would go nowhere until the next click
            }
            done.TrySetResult(answer);
        }
        void OnKey(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Finish(null);
        }
        panel.Finished += Finish;
        layer.KeyDown += OnKey;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            panel.OnShown();
            if (TopLevel?.FocusManager?.GetFocusedElement() is not Control focused || !panel.IsVisualAncestorOf(focused))
                panel.Focus();
        }, Avalonia.Threading.DispatcherPriority.Loaded);
        return done.Task;
    }
}
