using Avalonia.Media;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

public class PreferencesTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"everpoint-prefs-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Set_up_comes_back_next_time()
    {
        using (var store = new PreferencesStore(_path))
        {
            var vm = new MainViewModel(preferences: store);
            vm.SelectedTone = vm.Tones.First(t => t.Value is NylonGuitar);
            vm.ColorSlots[0].Color = Color.Parse("#2FA39A");
            vm.VisibleFrets = 22;
            vm.SelectedTuning = Tuning.Presets.First(t => t.OpenStringsMidi[0] == 38); // drop D
            vm.FlipNeck = true;
            vm.Bpm = 137;
            vm.SelectedMeter = vm.Meters.First(m => (int)m.Value == 3);
            vm.IsCountIn = true;
            vm.IsLooping = true;
        } // closing the app writes what is still waiting

        var again = new MainViewModel(preferences: new PreferencesStore(_path));
        Assert.IsType<NylonGuitar>(again.SelectedTone.Value);
        Assert.Equal(Color.Parse("#2FA39A"), again.DotColors[0]);
        Assert.Equal(22, again.VisibleFrets);
        Assert.Equal(38, again.Board.Tuning.OpenStringsMidi[0]);
        Assert.True(again.FlipNeck);
        Assert.Equal(137, again.Bpm);
        Assert.Equal(3, (int)again.SelectedMeter.Value);
        Assert.True(again.IsCountIn);
        Assert.True(again.IsLooping);
    }

    [Fact]
    public void Language_and_preferences_share_the_file_without_losing_each_other()
    {
        new AppSettings { Language = "uk" }.Save(_path);
        using (var store = new PreferencesStore(_path)) store.Save(new Preferences { Bpm = 90 });
        var settings = AppSettings.Load(_path);
        Assert.Equal("uk", settings.Language);
        Assert.Equal(90, settings.Preferences?.Bpm);
    }

    [Fact]
    public void Broken_values_are_ignored_and_defaults_kept()
    {
        using (var store = new PreferencesStore(_path))
            store.Save(new Preferences { Tone = "NoSuchTone", Tuning = [99, 0, 0, 0, 0, 0], DegreeColors = ["nonsense"], Bpm = 100000 });
        var vm = new MainViewModel(preferences: new PreferencesStore(_path));
        Assert.IsType<SteelAcoustic>(vm.SelectedTone.Value);
        Assert.Equal(40, vm.Board.Tuning.OpenStringsMidi[0]);
        Assert.InRange(vm.Bpm, 40, 300);
    }

    [Fact]
    public void Disabled_store_reads_and_writes_nothing()
    {
        using (var store = new PreferencesStore(_path, enabled: false)) store.Save(new Preferences { Bpm = 90 });
        Assert.False(File.Exists(_path));
    }
}
