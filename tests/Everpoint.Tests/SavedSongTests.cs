using System.IO.Compression;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;
using Xunit;

namespace Everpoint.Tests;

/// <summary>What was changed in a song and saved is there when it is opened from the library again (real files on disk).</summary>
public sealed class SavedSongTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"everpoint-{Guid.NewGuid():N}");
    private readonly JsonElementRepository _library;

    public SavedSongTests()
    {
        Directory.CreateDirectory(_folder);
        _library = new JsonElementRepository(Path.Combine(_folder, "library.json"));
        using var zip = ZipFile.Open(Path.Combine(_folder, "song.gp"), ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("Content/score.gpif").Open());
        writer.Write(GuitarProTests.Gpif);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class Dialogs(string file, JsonElementRepository library) : IDialogService
    {
        public Task<string?> AskTitleAsync(string suggested) => Task.FromResult<string?>(suggested);
        public Task<bool> ConfirmOverwriteAsync(string title) => Task.FromResult(true);
        public Task<SavedConstruction?> ShowLibraryAsync() => Task.FromResult(library.LoadAll().FirstOrDefault());
        public Task<string?> PickGuitarProFileAsync() => Task.FromResult<string?>(file);
        public Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks) => Task.FromResult<int?>(0);
        public Task ShowAboutAsync() => Task.CompletedTask;
    }

    private MainViewModel App()
    {
        var vm = new MainViewModel(repository: _library);
        vm.AttachDialogs(new Dialogs(Path.Combine(_folder, "song.gp"), _library));
        return vm;
    }

    private static List<string> Notes(MainViewModel vm) =>
        vm.PhraseSteps.Select(s => $"{s.Duration} {s.Tied} {string.Join(' ', s.Notes.Select(n => $"{n.StringIndex}:{n.Fret}"))} {string.Join(" ", s.Notes.Select(n => n.Technique?.Mark))}").ToList();

    [Fact]
    public void Edits_tempo_and_tuning_of_a_song_are_kept()
    {
        var vm = App();
        vm.ImportCommand.Execute(null);
        var imported = Notes(vm);
        vm.SelectStepCommand.Execute(0);
        vm.FretClickedCommand.Execute((2, 7));
        Assert.True(vm.SetTuning(Tuning.Presets[1])); // Drop D
        vm.Bpm = 80;
        var edited = Notes(vm);
        Assert.NotEqual(imported, edited);
        vm.SaveCommand.Execute(null);

        var again = App();
        again.LibraryCommand.Execute(null);
        Assert.Equal(edited, Notes(again));
        Assert.Equal(80, again.Bpm);
        Assert.Equal(Tuning.Presets[1].OpenStringsMidi, again.Board.Tuning.OpenStringsMidi);
        Assert.True(again.HasSong); // the band is still there
        Assert.Equal(vm.PhraseFacts, again.PhraseFacts);
    }

    [Fact]
    public void Song_never_saved_by_hand_opens_as_its_file_has_it()
    {
        var vm = App();
        vm.ImportCommand.Execute(null);
        Assert.Null(Assert.Single(_library.LoadAll()).Tuning);
        var again = App();
        again.LibraryCommand.Execute(null);
        Assert.Equal(Notes(vm), Notes(again));
    }

    [Fact]
    public void Own_phrase_comes_back_with_its_tempo_and_tuning()
    {
        var vm = App();
        vm.ModeIndex = (int)BuildMode.Phrase;
        vm.SetTuning(Tuning.Presets[1]);
        vm.FretClickedCommand.Execute((0, 2));
        vm.Bpm = 140;
        vm.SaveCommand.Execute(null);

        var again = App();
        again.LibraryCommand.Execute(null);
        Assert.Equal(140, again.Bpm);
        Assert.Equal(Tuning.Presets[1].OpenStringsMidi, again.Board.Tuning.OpenStringsMidi);
        Assert.Equal(Notes(vm), Notes(again));
    }
}
