using Everpoint.Core.Model;
using Everpoint.Core.Sound;
using Everpoint.Core.Storage;

namespace Everpoint.App.ViewModels;

/// <summary>The pieces that come with the app: one is open from the start, each in the tone it is written for.</summary>
public partial class MainViewModel
{
    // the user's own tone and tuning while a piece has lent its own: they are what is remembered, and the tone comes back
    private Choice? _ownTone;
    private IReadOnlyList<int>? _ownTuning;
    private bool _hasPlayed;

    /// <summary>Nothing has been played yet: ▶ glows to show where to begin.</summary>
    public bool InvitesToPlay => !_hasPlayed;

    /// <summary>The app opens with something to play: one press of ▶ and the neck comes alive.</summary>
    public void OpenStartPiece()
    {
        OpenLent(FeaturedCatalogue.Start.ToConstruction());
        Status = Localization.Strings.Status_Ready;
    }

    /// <summary>Opens a piece without taking its tone, tuning and tempo for the user's own choice.</summary>
    private void OpenLent(SavedConstruction piece)
    {
        var own = Board.Tuning.OpenStringsMidi;
        var loading = _loadingPreferences;
        _loadingPreferences = true; // not a choice of the user's: nothing to remember
        try
        {
            OpenConstruction(piece);
            if (!own.SequenceEqual(Board.Tuning.OpenStringsMidi)) _ownTuning = own;
        }
        finally
        {
            _loadingPreferences = loading;
        }
    }

    /// <summary>A piece's tone (null = the user's own again), without the chord that choosing a tone plays.</summary>
    private void LendTone(string? id)
    {
        var tone = id is null ? _ownTone : Tones.FirstOrDefault(t => ((Instrument)t.Value).Id == id);
        if (tone is null) return;
        var own = id is null ? null : _ownTone ?? SelectedTone;
        var loading = _loadingPreferences;
        _loadingPreferences = true;
        try
        {
            SelectedTone = tone;
        }
        finally
        {
            _loadingPreferences = loading;
        }
        _ownTone = own;
    }
}
