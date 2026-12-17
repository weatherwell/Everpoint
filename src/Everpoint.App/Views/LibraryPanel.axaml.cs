using Everpoint.App.Controls;
using Avalonia.Interactivity;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;

namespace Everpoint.App.Views;

/// <summary>The library closes with this to have the editor's phrase published, or a piece reported.</summary>
public sealed record CommunityRequest(CommunityTrack? Report);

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

    private async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel { IsSaving: false, HasSelection: true } vm && await vm.FetchSelectedAsync() is { } item) Close(item);
    }

    private void OnPublish(object? sender, RoutedEventArgs e) => Close(new CommunityRequest(null));

    private void OnReport(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not LibraryViewModel vm) return;
        if (vm.Selected?.Track is { } track) Close(new CommunityRequest(track));
        else vm.AskToSelect();
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LibraryViewModel { IsSaving: true, CanSave: true } vm) Close(vm.Title.Trim());
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close(null);
}
