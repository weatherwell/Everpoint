using System.Collections.ObjectModel;
using System.Windows.Input;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;
using Everpoint.Core.Model;
using Everpoint.App.Localization;

namespace Everpoint.App.ViewModels;

/// <summary>One row in the library list.</summary>
/// <param name="featured">A piece that comes with the app: who it is by instead of what it is, its tempo instead of a date.</param>
public sealed class LibraryItemViewModel(SavedConstruction item, FeaturedPiece? featured = null)
{
    public SavedConstruction Item { get; } = item;
    public string Title => Item.Title;
    public string Kind => featured is not null ? featured.By : $"{KindName(Item.Element)} · {Item.Element.Name}";

    private static string KindName(MusicElement element) => element switch
    {
        Note => Strings.Tab_Note,
        Interval => Strings.Tab_Interval,
        Chord => Strings.Tab_Chord,
        Scale => Strings.Tab_Scale,
        Voicing => Strings.Tab_Voicing,
        Phrase => Strings.Tab_Phrase,
        _ => element.GetType().Name,
    };
    public string Date => featured is not null ? $"{featured.Meter} · {featured.Tempo} BPM" : Item.CreatedAt.ToString("g");
}

public sealed class LibraryViewModel : ViewModelBase
{
    private readonly IElementRepository _repository;
    private LibraryItemViewModel? _selected;
    private string _status = "";

    /// <param name="saveTitle">Saving: the list is shown with a title field under it, filled with this.</param>
    public LibraryViewModel(IElementRepository repository, string? saveTitle = null)
    {
        _repository = repository;
        IsSaving = saveTitle is not null;
        _title = saveTitle ?? "";
        DeleteCommand = new RelayCommand(Delete);
        ShowFeaturedCommand = new RelayCommand(p => { if (p is bool featured) IsFeatured = featured; });
        Reload();
        if (IsBrowsing && IsEmpty && Status == "") IsFeatured = true; // nothing saved yet: something to open all the same
    }

    public ObservableCollection<LibraryItemViewModel> Items { get; } = [];

    public LibraryItemViewModel? Selected
    {
        get => _selected;
        set
        {
            if (!SetField(ref _selected, value)) return;
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(CanDelete));
            if (IsSaving && value is not null) Title = value.Title; // saving over an item: pick it in the list
        }
    }

    public bool HasSelection => Selected is not null;
    public bool CanDelete => HasSelection && !IsFeatured;

    private bool _isFeatured;

    /// <summary>The pieces that come with the app instead of the user's own.</summary>
    public bool IsFeatured
    {
        get => _isFeatured;
        private set
        {
            if (!SetField(ref _isFeatured, value)) return;
            Selected = null;
            OnPropertyChanged(nameof(CanDelete));
            OnPropertyChanged(nameof(IsDeleteVisible));
            Reload();
        }
    }

    public bool IsDeleteVisible => !IsFeatured;
    public ICommand ShowFeaturedCommand { get; }

    /// <summary>Opened from Save: a title field and a Save button instead of Open.</summary>
    public bool IsSaving { get; }
    public bool IsBrowsing => !IsSaving;

    private string _title;

    public string Title
    {
        get => _title;
        set { if (SetField(ref _title, value)) OnPropertyChanged(nameof(CanSave)); }
    }

    public bool CanSave => !string.IsNullOrWhiteSpace(Title);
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
        if (IsFeatured)
        {
            foreach (var piece in FeaturedCatalogue.Pieces) Items.Add(new LibraryItemViewModel(piece.ToConstruction(), piece));
            OnPropertyChanged(nameof(IsEmpty));
            return;
        }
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
        if (!CanDelete || Selected is null) return;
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
