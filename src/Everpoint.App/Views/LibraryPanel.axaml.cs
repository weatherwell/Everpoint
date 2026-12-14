using Everpoint.App.Controls;
using Avalonia.Interactivity;
using Everpoint.App.ViewModels;

namespace Everpoint.App.Views;

public partial class LibraryPanel : DialogPanel
{
    public LibraryPanel() => InitializeComponent();

    public LibraryPanel(LibraryViewModel vm) : this()
    {
        DataContext = vm;
        DialogTitle = vm.IsSaving ? Localization.Strings.Save_Title : Localization.Strings.Library_Title;
    }

    public override void OnShown()
    {
        if (DataContext is not LibraryViewModel { IsSaving: true }) return;
        TitleBox.Focus();
        TitleBox.SelectAll();
    }

    private void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel { IsSaving: false, Selected: { } selected }) Close(selected.Item);
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel { IsSaving: true, CanSave: true } vm) Close(vm.Title.Trim());
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(null);
}
