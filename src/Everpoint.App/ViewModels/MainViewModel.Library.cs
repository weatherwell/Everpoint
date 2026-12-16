using Everpoint.App.Localization;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Import;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;

namespace Everpoint.App.ViewModels;

/// <summary>Songs in the library: an imported song is copied in right away and opens again with all its tracks.</summary>
public partial class MainViewModel
{
    /// <summary>Where what is shown came from: its library title (and song copy), offered again when saving.</summary>
    private sealed record Origin(string Title, string? SongFile, BuildMode Mode);

    private Origin? _origin;

    /// <summary>
    /// A freshly imported song goes straight into the library as its own copy of the file (the original can then
    /// move or vanish). The same song imported again is not added twice.
    /// </summary>
    private void AddSongToLibrary(string path, int track)
    {
        if (_repository is null || _song is null) return;
        var title = SongTitle;
        try
        {
            var same = _repository.LoadAll().FirstOrDefault(i => i.SongFile is not null && i.Title == title);
            if (same is not null && _repository.SongPath(same.SongFile!) is not null)
            {
                _origin = new Origin(same.Title, same.SongFile, BuildMode.Phrase);
                SetVideo(same.VideoId, same.VideoShift);
                return;
            }
            var copy = _repository.AddSong(path);
            _repository.Save(new SavedConstruction(title, _phrase) { SongFile = copy, Track = track });
            _origin = new Origin(title, copy, BuildMode.Phrase);
            Status = string.Format(Strings.Status_ImportedToLibrary, title);
        }
        catch (Exception ex) when (ex is EverpointException or NotSupportedException)
        {
            Logger.Error("Couldn't add the song to the library", ex); // it is open anyway
        }
    }

    /// <summary>Opens the library's copy of a song on its saved track, as the user last saved it; false if it can't be read.</summary>
    private bool TryOpenSongCopy(string path, SavedConstruction saved)
    {
        try
        {
            var file = GuitarProFile.Open(path);
            var playable = file.Tracks.Where(t => t.IsSixStringGuitar).Select(t => t.Index).ToList();
            if (playable.Count == 0) return false;
            ModeIndex = (int)BuildMode.Phrase;
            if (saved.Track is { } track && playable.Contains(track))
                OpenSong(file, track, saved.Tuning is null ? null : saved.Element as Phrase, saved.Tuning);
            else OpenSong(file, playable[0]);
            return true;
        }
        catch (EverpointException ex)
        {
            Logger.Error("Song copy in the library can't be opened", ex);
            return false;
        }
    }
}
