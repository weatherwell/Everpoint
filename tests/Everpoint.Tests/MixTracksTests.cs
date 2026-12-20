using Everpoint.App.ViewModels;
using Everpoint.Core.Import;
using Xunit;

namespace Everpoint.Tests;

public class MixTracksTests
{
    [Fact]
    public void BackingTracksKnowTheirTrackNumber()
    {
        var track = new BackingTrack("Bass", BackingKind.Bass, [], 2);
        Assert.Equal(2, track.Index);
        Assert.Equal(-1, new BackingTrack("x", BackingKind.Other, []).Index);
    }

    [Fact]
    public void WithoutASongThereAreNoTracksToList()
    {
        var vm = new MainViewModel();
        Assert.Empty(vm.MixTracks);
        Assert.False(vm.ShowsMixTracks);
    }

    [Fact]
    public void EveryTrackIsListedYoursFirstAndEachCanBeSwitchedOff()
    {
        var vm = new MainViewModel();
        // the bass plays in the first bar (the fixture's own bass is silent: a silent track isn't listed)
        vm.OpenSong(GuitarProFile.FromXml(GuitarProTests.Gpif.Replace("<Bars>0 1</Bars>", "<Bars>0 2</Bars>")), 0);
        Assert.True(vm.ShowsMixTracks);
        Assert.False(vm.ShowsBandChips);
        Assert.Equal(["Guitar", "Bass"], vm.MixTracks.Select(t => t.Name.Trim()));
        Assert.True(vm.MixTracks[0].IsMine);
        Assert.All(vm.MixTracks, t => Assert.True(t.IsHeard));

        vm.MixTracks[1].IsHeard = false; // the only other track: the band is off
        Assert.False(vm.IsBandOn);
        Assert.False(vm.MixTracks[1].IsHeard);

        vm.MixTracks[1].IsHeard = true;
        Assert.True(vm.IsBandOn);

        vm.MixTracks[0].IsHeard = false; // yours left out: the backing track
        Assert.True(vm.IsBackingTrack);
        Assert.True(vm.MixTracks[1].IsHeard);
    }
}
