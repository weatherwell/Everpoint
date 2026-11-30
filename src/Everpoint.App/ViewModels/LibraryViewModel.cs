using System.Collections.ObjectModel;
using System.Windows.Input;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;

namespace Everpoint.App.ViewModels;

/// <summary>One row in the library list.</summary>
public sealed class LibraryItemViewModel(SavedConstruction item)
{
    public SavedConstruction Item { get; } = item;
    public string Title => Item.Title;
    public string Kind => $"{Item.Element.GetType().Name} · {Item.Element.Name}";
    public string Date => Item.CreatedAt.ToString("g");
}

public sealed class LibraryViewModel : ViewModelBase
{
    private readonly IElementRepository _repository;
    private LibraryItemViewModel? _selected;
    private string _status = "";

    public LibraryViewModel(IElementRepository repository)
    {
        _repository = repository;
        DeleteCommand = new RelayCommand(Delete);
        Reload();
    }

    public ObservableCollection<LibraryItemViewModel> Items { get; } = [];

    public LibraryItemViewModel? Selected
    {
        get => _selected;
        set
        {
            if (SetField(ref _selected, value)) OnPropertyChanged(nameof(HasSelection));
        }
    }

    public bool HasSelection => Selected is not null;
    public bool IsEmpty => Items.Count == 0;

    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    public ICommand DeleteCommand { get; }

    private void Reload()
    {
        Items.Clear();
        try
        {
            foreach (var item in _repository.LoadAll().OrderByDescending(i => i.CreatedAt))
                Items.Add(new LibraryItemViewModel(item));
        }
        catch (StorageException ex)
        {
            Status = ex.Message;
        }
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void Delete()
    {
        if (Selected is null) return;
        try
        {
            _repository.Delete(Selected.Item.Id);
            Logger.Info($"Deleted from library: {Selected.Title}");
            Reload();
        }
        catch (StorageException ex)
        {
            Logger.Error("Delete failed", ex);
            Status = ex.Message;
        }
    }
}
