using Avalonia.Controls;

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

    /// <summary>Called once the dialog is on screen (to focus a field, select a row).</summary>
    public virtual void OnShown() { }
}
