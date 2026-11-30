using Avalonia.Controls;
using Everpoint.App.ViewModels;
using Everpoint.App.Views;
using Everpoint.Core.Contracts;
using Everpoint.Core.Storage;

namespace Everpoint.App.Services;

public sealed class DialogService(Window owner, IElementRepository repository) : IDialogService
{
    public Task<string?> AskTitleAsync(string suggested) =>
        new SaveDialog(suggested).ShowDialog<string?>(owner);

    public Task<SavedConstruction?> ShowLibraryAsync() =>
        new LibraryWindow(new LibraryViewModel(repository)).ShowDialog<SavedConstruction?>(owner);
}
