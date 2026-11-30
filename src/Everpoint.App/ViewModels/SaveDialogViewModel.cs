namespace Everpoint.App.ViewModels;

public sealed class SaveDialogViewModel : ViewModelBase
{
    private string _title;

    public SaveDialogViewModel(string suggested) => _title = suggested;

    public string Title
    {
        get => _title;
        set
        {
            if (SetField(ref _title, value)) OnPropertyChanged(nameof(CanSave));
        }
    }

    /// <summary>An empty title is not accepted.</summary>
    public bool CanSave => !string.IsNullOrWhiteSpace(Title);
}
