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

    [Fact]
    public void A_new_song_starts_with_every_track_heard()
    {
        var vm = new MainViewModel();
        var gpif = GuitarProTests.Gpif.Replace("<Bars>0 1</Bars>", "<Bars>0 2</Bars>");
        vm.OpenSong(GuitarProFile.FromXml(gpif), 0);
        vm.MixTracks[1].IsHeard = false;
        vm.MixTracks[0].IsHeard = false; // the last song left with nobody heard
        Assert.False(vm.IsBandOn);
        Assert.True(vm.IsBackingTrack);

        vm.OpenSong(GuitarProFile.FromXml(gpif), 0);
        Assert.True(vm.IsBandOn);
        Assert.False(vm.IsBackingTrack);
        Assert.All(vm.MixTracks, t => Assert.True(t.IsHeard));
    }

    [Fact]
    public void SoloLeavesOnlyTheSoloedHeardAndMuteSilencesOne()
    {
        var vm = new MainViewModel();
        vm.OpenSong(GuitarProFile.FromXml(GuitarProTests.Gpif.Replace("<Bars>0 1</Bars>", "<Bars>0 2</Bars>")), 0);
        var (mine, bass) = (vm.MixTracks[0], vm.MixTracks[1]);

        bass.IsSolo = true; // only the bass: yours is left out, as a backing track
        Assert.True(bass.IsHeard);
        Assert.False(mine.IsHeard);
        Assert.True(vm.IsBackingTrack);
        Assert.True(vm.IsBandOn);
        Assert.True(bass.IsSolo); // the switches' own setters did not undo the solo

        mine.IsSolo = true; // both soloed: both heard
        Assert.True(mine.IsHeard);
        Assert.False(vm.IsBackingTrack);

        mine.IsSolo = bass.IsSolo = false;
        bass.IsMuted = true;
        Assert.False(bass.IsHeard);
        Assert.False(vm.IsBandOn);
        Assert.True(mine.IsHeard);

        bass.IsSolo = true; // a solo lifts the mute
        Assert.False(bass.IsMuted);
        Assert.True(bass.IsHeard);

        Assert.True(vm.IsBackingTrack); // the bass alone
        vm.IsBackingTrack = false; // an outside switch starts over: everyone, no solo
        Assert.False(bass.IsSolo);
        Assert.All(vm.MixTracks, t => Assert.True(t.IsHeard));
    }

    [Fact]
    public void EachTrackHasItsOwnLevel()
    {
        var vm = new MainViewModel();
        vm.OpenSong(GuitarProFile.FromXml(GuitarProTests.Gpif.Replace("<Bars>0 1</Bars>", "<Bars>0 2</Bars>")), 0);
        Assert.All(vm.MixTracks, t => Assert.Equal(1, t.Volume));
        vm.MixTracks[1].Volume = 0.4;
        vm.MixTracks[0].Volume = 5; // kept within 0 to 2
        Assert.Equal(0.4, vm.MixTracks[1].Volume, 3);
        Assert.Equal(2, vm.MixTracks[0].Volume);
    }

    [Theory]
    [InlineData(1.0, "0.0 dB")]
    [InlineData(2.0, "+6.0 dB")]
    [InlineData(0.5, "−6.0 dB")]
    [InlineData(0.0, "−∞ dB")]
    public void TheLevelReadsInDecibels(double gain, string text)
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try { Assert.Equal(text, MixTrackViewModel.Decibels(gain)); }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }
}
