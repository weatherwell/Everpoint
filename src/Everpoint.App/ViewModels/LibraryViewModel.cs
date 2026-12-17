using System.Collections.ObjectModel;
using System.Windows.Input;
using Everpoint.Core.Contracts;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;
using Everpoint.Core.Model;
using Everpoint.App.Localization;
using Everpoint.App.Services;

namespace Everpoint.App.ViewModels;

/// <summary>One row in the library list.</summary>
/// <param name="item">Null for a piece of the Community catalogue: its notes are fetched when it is opened.</param>
/// <param name="featured">A piece that comes with the app: who it is by instead of what it is, its tempo instead of a date.</param>
public sealed class LibraryItemViewModel(SavedConstruction? item, FeaturedPiece? featured = null, CommunityTrack? track = null)
{
    public SavedConstruction Item => item ?? throw new InvalidOperationException("Not fetched yet");
    public CommunityTrack? Track => track;
    public string Title => track?.Title ?? Item.Title;
    public string Kind => track is not null ? $"{track.Composer} · {(track.Author is { Length: > 0 } by ? string.Format(Strings.Community_By, by) + " · " : "")}{string.Format(Strings.Community_Bars, track.Bars)} · {track.Tempo} BPM" : featured is not null ? featured.By : $"{KindName(Item.Element)} · {Item.Element.Name}";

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
    public string Date => track is not null ? track.Created.ToString("d") : featured is not null ? $"{featured.Meter} · {featured.Tempo} BPM" : Item.CreatedAt.ToString("g");
}

public sealed class LibraryViewModel : ViewModelBase
{
    private readonly IElementRepository _repository;
    private LibraryItemViewModel? _selected;
    private string _status = "";

    /// <param name="saveTitle">Saving: the list is shown with a title field under it, filled with this.</param>
    /// <param name="community">The catalogue on the server; null = no such tab (the desktop).</param>
    public LibraryViewModel(IElementRepository repository, string? saveTitle = null, Community? community = null)
    {
        _repository = repository;
        _community = community;
        ShowCommunityCommand = new RelayCommand(() => ShowCommunity());
        IsSaving = saveTitle is not null;
        _title = saveTitle ?? "";
        DeleteCommand = new RelayCommand(Delete);
        ShowFeaturedCommand = new RelayCommand(p => { if (p is bool featured) (IsCommunity, IsFeatured) = (false, featured); });
        _isFeatured = IsBrowsing; // saving: only among one's own
        Reload();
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
    public bool CanDelete => HasSelection && IsMine;
    public bool IsMine => !IsFeatured && !IsCommunity;

    private bool _isFeatured;

    /// <summary>The pieces that come with the app instead of the user's own.</summary>
    public bool IsFeatured
    {
        get => _isFeatured;
        private set
        {
            if (!SetField(ref _isFeatured, value)) return;
            OnTabChanged();
        }
    }

    private void OnTabChanged()
    {
        Selected = null;
        Status = "";
        OnPropertyChanged(nameof(CanDelete));
        OnPropertyChanged(nameof(IsMine));
        Reload();
    }

    // ---- Community: what others have published ----

    private readonly Community? _community;
    private bool _isCommunity;
    private string _search = "";
    private int _asked;

    public bool HasCommunity => _community is not null && IsBrowsing;
    public ICommand ShowCommunityCommand { get; }

    public bool IsCommunity
    {
        get => _isCommunity;
        private set
        {
            if (!SetField(ref _isCommunity, value)) return;
            OnPropertyChanged(nameof(IsMine));
            if (!value && !IsFeatured) OnTabChanged(); // back to one's own; Featured changes the list itself
        }
    }

    public void ShowCommunity()
    {
        if (!HasCommunity || IsCommunity) return;
        _isFeatured = false;
        OnPropertyChanged(nameof(IsFeatured));
        IsCommunity = true;
        OnTabChanged();
    }

    /// <summary>The server has answered that the catalogue runs: only then is there somewhere to publish.</summary>
    public bool IsCommunityOpen { get => _isCommunityOpen; private set => SetField(ref _isCommunityOpen, value); }
    private bool _isCommunityOpen;

    /// <summary>Title or author; the list follows as one types.</summary>
    public string Search
    {
        get => _search;
        set { if (SetField(ref _search, value ?? "")) _ = LoadCommunityAsync(wait: 350); }
    }

    /// <summary>What to say in place of an empty list.</summary>
    public string EmptyText { get => _emptyText; private set => SetField(ref _emptyText, value); }
    private string _emptyText = Strings.Library_Empty;

    internal async Task LoadCommunityAsync(int wait = 0)
    {
        if (_community is null) return;
        var asked = ++_asked;
        if (wait > 0) await Task.Delay(wait);
        if (asked != _asked || !IsCommunity) return; // typed on, or another tab meanwhile
        EmptyText = Items.Count == 0 ? Strings.Community_Loading : EmptyText;
        IReadOnlyList<CommunityTrack> tracks = [];
        string empty;
        try
        {
            var list = await _community.ListAsync(Search);
            tracks = list.Tracks;
            IsCommunityOpen = list.IsOpen;
            empty = !list.IsOpen ? Strings.Community_Closed : Search.Trim().Length > 0 ? Strings.Community_NothingFound : Strings.Community_Empty;
        }
        catch (CommunityException ex) { empty = ex.Message; }
        if (asked != _asked || !IsCommunity) return;
        Items.Clear();
        foreach (var track in tracks) Items.Add(new LibraryItemViewModel(null, track: track));
        EmptyText = empty;
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>The selected piece with its notes; null = it couldn't be fetched, <see cref="Status"/> says why.</summary>
    public async Task<SavedConstruction?> FetchSelectedAsync()
    {
        if (Selected is not { } selected) return null;
        if (selected.Track is not { } track) return selected.Item;
        Status = Strings.Community_Opening;
        try { return await _community!.OpenAsync(track.Id); }
        catch (CommunityException ex) { Status = ex.Message; return null; }
    }

    /// <summary>Report was pressed with nothing selected.</summary>
    public void AskToSelect() => Status = Strings.Community_SelectToReport;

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
        if (IsCommunity)
        {
            EmptyText = Strings.Community_Loading;
            OnPropertyChanged(nameof(IsEmpty));
            _ = LoadCommunityAsync();
            return;
        }
        EmptyText = Strings.Library_Empty;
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
