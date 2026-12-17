using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia;
using Avalonia.VisualTree;

namespace Everpoint.App.Controls;

/// <summary>
/// The inside of a dialog (library, track list, about…). The same panel is shown in its own window on the desktop
/// and over the page in the browser: <see cref="Services.IDialogHost"/> decides which.
/// </summary>
public class DialogPanel : UserControl
{
    public string DialogTitle { get; set; } = "";

    /// <summary>Width of the dialog; its height is fixed when set, otherwise it fits the contents.</summary>
    public double DialogWidth { get; set; } = 460;
    public double DialogHeight { get; set; } = double.NaN;

    /// <summary>Raised once, with what the dialog answers (null = cancelled).</summary>
    public event Action<object?>? Finished;

    private bool _finished;

    protected void Close(object? result = null)
    {
        if (_finished) return;
        _finished = true;
        Finished?.Invoke(result);
    }

    /// <summary>
    /// Enter in one of these boxes goes on to the next one that is shown; in the last one it presses the default button.
    /// </summary>
    protected void EnterMovesOn(params TextBox[] order) => AddHandler(KeyDownEvent, (_, e) =>
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || e.Source is not Visual source) return;
        var at = Array.FindIndex(order, box => box == source || box.IsVisualAncestorOf(source));
        if (at < 0 || order[at].AcceptsReturn) return;
        var next = order.Skip(at + 1).FirstOrDefault(box => box.IsEffectivelyVisible && box.IsEffectivelyEnabled);
        if (next is null) return;
        e.Handled = true;
        next.Focus(NavigationMethod.Tab);
        next.SelectAll();
    }, RoutingStrategies.Tunnel);

    /// <summary>Called once the dialog is on screen (to focus a field, select a row).</summary>
    public virtual void OnShown() { }
}
