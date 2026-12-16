using System.Globalization;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;

namespace Everpoint.Tests;

/// <summary>Tempo changes between bars, and metronome clicks that follow them.</summary>
public class TempoAndClickTests
{
    /// <summary>Two 4/4 bars at 120, then one 6/8 bar at half speed (60); every step a quarter-note rest.</summary>
    private static Phrase SlowingDown()
    {
        var steps = Enumerable.Range(0, 8).Select(_ => PhraseStep.Rest(NoteDuration.Quarter)).ToList();
        steps.AddRange(Enumerable.Range(0, 3).Select(_ => PhraseStep.Rest(NoteDuration.Quarter)));
        return new Phrase(steps, 120, 4, [new PhraseBar(4, 4), new PhraseBar(4, 4), new PhraseBar(6, 8, TempoScale: 0.5)]);
    }

    [Fact]
    public void Seconds_and_positions_follow_the_tempo_of_each_bar()
    {
        var p = SlowingDown();
        Assert.Equal(4.0, p.SecondsAt(2), 9);            // two bars of 4/4 at 120 = 4 s
        Assert.Equal(5.0, p.SecondsAt(2.25), 9);         // a quarter at 60 = 1 s
        Assert.Equal(2.25, p.WholeAt(5.0), 9);
        Assert.Equal(1.0, p.WholeAt(p.SecondsAt(1.0)), 9);
        Assert.Equal(60, p.TempoAt(2.5), 9);
    }

    [Fact]
    public void Playback_timing_uses_the_tempo_map_and_the_speed_slider_keeps_it()
    {
        var player = new RecordingAudioPlayer();
        SlowingDown().Play(player);
        Assert.Equal(Enumerable.Repeat(500, 8).Concat(Enumerable.Repeat(1000, 3)), player.Rests);

        var half = new RecordingAudioPlayer();
        SlowingDown().WithTempo(60).Play(half);          // 50 % speed: everything twice as long, still slowing down
        Assert.Equal(Enumerable.Repeat(1000, 8).Concat(Enumerable.Repeat(2000, 3)), half.Rests);
    }

    [Fact]
    public void A_part_of_the_song_keeps_the_tempo_it_has_there()
    {
        Assert.Equal(60, SlowingDown().Range(8, 10).TempoAt(0));
    }

    [Fact]
    public void Clicks_fall_on_every_beat_of_every_bar_through_tempo_and_meter_changes()
    {
        var p = SlowingDown();
        var renderer = new WaveRenderer();
        p.Play(renderer);
        ClickTrackRenderer.AddPhraseClicks(renderer, p, accents: true);
        var samples = renderer.ToSamples();

        // 4/4 at 120: a click every 0.5 s; then 6/8 at 60: an eighth = 0.5 s
        double[] expected = [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 5, 5.5, 6, 6.5];
        foreach (var t in expected)
        {
            var at = (int)(t * WaveRenderer.SampleRate);
            Assert.True(samples.Skip(at).Take(200).Max(s => Math.Abs((int)s)) > 1000, $"no click at {t} s");
            if (at > 2000) Assert.True(samples.Skip(at - 2000).Take(1500).Max(s => Math.Abs((int)s)) < 50, $"noise before {t} s");
        }
    }

    private sealed class FakeSound : ISoundService
    {
        public Instrument Instrument { get; set; } = new SteelAcoustic();
        public bool IsLowLatency => true;
        public List<string> Calls { get; } = [];
        public void Play(IPlayable element) { }
        public Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
        {
            Calls.Add(clicks is { } c ? (c ? "phrase with accented clicks" : "phrase with even clicks") : "phrase");
            return Task.CompletedTask;
        }
        public Task PlayCountInAsync(double bpm, int beats) { Calls.Add(string.Create(CultureInfo.InvariantCulture, $"count-in at {bpm:0}")); return Task.CompletedTask; }
        public void PausePhrase() { }
        public void ResumePhrase() { }
        public void StopPhrase() => Calls.Add("stop");
        public void SeekPhrase(double whole) { }
        public bool IsPhrasePlaying => true;
        public bool IsPhrasePaused => false;
        public double? PhrasePositionWhole => 0;
    }

    [Fact]
    public void With_the_metronome_on_the_clicks_come_inside_the_phrase()
    {
        var sound = new FakeSound();
        var vm = new MainViewModel(sound) { ModeIndex = (int)BuildMode.Phrase, Bpm = 100 };
        vm.FretClickedCommand.Execute((0, 3));
        vm.ToggleMetronomeCommand.Execute(null);
        sound.Calls.Clear();

        vm.PlayCommand.Execute(null);
        Assert.Equal("phrase with accented clicks", sound.Calls.Last());

        vm.ToggleMetronomeCommand.Execute(null);   // metronome off while playing: the phrase is re-rendered without clicks
        Assert.Equal("phrase", sound.Calls.Last());
    }

    [Fact]
    public void The_shown_tempo_follows_the_selected_or_playing_bar()
    {
        var vm = new MainViewModel(new FakeSound()) { ModeIndex = (int)BuildMode.Phrase };
        vm.ImportPhrase(SlowingDown());      // 120, then 60 in the last bar
        Assert.StartsWith("120 BPM", vm.PhraseFacts);
        vm.SelectStepCommand.Execute(9);
        Assert.StartsWith("60 BPM", vm.PhraseFacts);
        Assert.StartsWith("60 BPM", vm.SpeedText);
        Assert.Contains("60", vm.BpmText);
    }
}
