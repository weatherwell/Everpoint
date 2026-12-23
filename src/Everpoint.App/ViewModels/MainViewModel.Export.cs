using System.Windows.Input;
using Everpoint.App.Localization;
using Everpoint.App.Services;
using Everpoint.Core.Export;
using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.App.ViewModels;

/// <summary>Export: what is shown as audio (WAV), as MIDI for a DAW, and a phrase as a Guitar Pro file or plain-text tab.</summary>
public sealed partial class MainViewModel
{
    private ICommand? _exportCommand;
    public ICommand ExportCommand => _exportCommand ??= new RelayCommand(async () => await ExportAsync());

    private async Task ExportAsync()
    {
        if (_dialogs is null) return;
        var isPhrase = Current is Phrase { IsEmpty: false };
        if (Current is Phrase { IsEmpty: true })
        {
            Status = Strings.Export_Empty;
            return;
        }
        var name = ExportName();
        var path = await _dialogs.PickExportFileAsync(name, isPhrase ? ["wav", "mid", "gp", "txt"] : ["wav", "mid"]);
        if (path is null) return;
        try
        {
            Status = Strings.Export_Working;
            var bytes = await ExportBytesAsync(Path.GetExtension(path).TrimStart('.').ToLowerInvariant(), name);
            await File.WriteAllBytesAsync(path, bytes);
            await _dialogs.FinishExportAsync(path);
            Status = string.Format(Strings.Export_Done, Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Error("Export failed", ex);
            Status = Strings.Export_Failed;
        }
    }

    /// <summary>The file's contents for a format: the extension picks it (unknown ones get WAV).</summary>
    internal async Task<byte[]> ExportBytesAsync(string format, string name)
    {
        var program = MidiExport.ProgramFor(_sound?.Instrument ?? new Core.Sound.CleanElectric());
        if (Current is not Phrase phrase)
            return format switch
            {
                "mid" or "midi" => MidiExport.FromElement(Current, name, program),
                _ => _sound is null ? [] : await _sound.RenderWavAsync(Current),
            };

        var heard = phrase.WithTempo(EffectiveTempo); // at the tempo and speed set
        var band = HasSong ? BandParts() : [];
        switch (format)
        {
            case "mid" or "midi":
                return MidiExport.FromPhrase(heard, name, program, band); // every track, for a DAW
            case "gp": // the written tempo: the practice speed is only for listening
                var written = phrase.WithTempo((int)Bpm);
                return _song is { } song && SelectedTrack?.Value is int track
                    ? GuitarProExport.FromSong(song, track, written, Board.Tuning)
                    : GuitarProExport.FromPhrase(written, name, Board.Tuning, program);
            case "txt":
                return System.Text.Encoding.UTF8.GetBytes(TextTab.Write(heard, OpenStringNames, name));
            default:
                if (_sound is null) return [];
                var playing = IsBandOn || IsBackingTrack ? band.Where(p => !_mutedTracks.Contains(p.Index)).ToList() : [];
                return await _sound.RenderWavAsync(heard, playing.Count > 0
                    ? new BackingPart(playing, 0, IsBackingTrack ? BackingTrackVolume : 1, MainMuted: IsBackingTrack, Main: _phrase,
                        Gains: TrackGains(), MainVolume: MineVolume)
                    : MineVolume is var mine && Math.Abs(mine - 1) > 1e-3 ? new BackingPart([], 0, MainVolume: mine) : null); // as you hear it: with the band, or the backing track alone
        }
    }

    /// <summary>A file name from what is shown: its library title, the song, or the element's own name.</summary>
    private string ExportName()
    {
        var name = _origin is { } o && o.Mode == _mode ? o.Title : HasSong ? SongTitle : Current.Name;
        if (HasSong && SelectedTrack?.Label is { Length: > 0 } track && !name.Contains(track)) name += $" ({track})";
        var bad = Path.GetInvalidFileNameChars().Concat(['/', ':', '\\']).ToHashSet();
        return new string(name.Select(c => bad.Contains(c) ? '-' : c).ToArray()).Trim();
    }
}
