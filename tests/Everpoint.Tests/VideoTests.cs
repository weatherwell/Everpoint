using System.IO.Compression;
using Avalonia;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Import;
using Everpoint.Core.Contracts;
using Everpoint.Core.Model;
using Everpoint.Core.Sound;
using Everpoint.Core.Storage;

namespace Everpoint.Tests;

/// <summary>A song heard from its recording: the video is the clock.</summary>
public class VideoTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "everpoint-video-" + Guid.NewGuid());
    private readonly JsonElementRepository _library;

    public VideoTests()
    {
        Directory.CreateDirectory(_folder);
        _library = new JsonElementRepository(Path.Combine(_folder, "library.json"));
        using var zip = ZipFile.Open(Path.Combine(_folder, "song.gp"), ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("Content/score.gpif").Open());
        writer.Write(GuitarProTests.Gpif);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class Clicks : IMetronome
    {
        public readonly List<(double In, bool Accent)> Set = [];
        public int Cancels;
        public bool IsRunning => false;
        public void Start(int bpm, int beatsPerBar = 4) { }
        public void Stop() { }
        public void ClickIn(double seconds, bool accent) => Set.Add((seconds, accent));
        public void CancelClicks() => Cancels++;
    }

    [Fact]
    public async Task The_metronome_clicks_over_the_video_on_its_beats()
    {
        var (video, clicks) = (new FakeVideo(), new Clicks());
        var sound = new VideoSound(new Synth(), video, clicks);
        var song = Quarters(8, 120); // a beat every half second, from the second 2 of the video
        sound.SetVideo(new VideoPart(song, 0, Shift: 2));
        await sound.PlayPhraseAsync(song, loop: false, clicks: true);
        _ = sound.PictureWhole;
        Assert.Empty(clicks.Set); // loading: no clicks yet
        (video.Time, video.IsRunning) = (1.9, true);
        _ = sound.PictureWhole;
        Assert.Equal((0.1, true), (Math.Round(clicks.Set.Single().In, 6), clicks.Set.Single().Accent)); // the first beat, accented
        video.Time = 2.3;
        _ = sound.PictureWhole;
        Assert.Equal(2, clicks.Set.Count); // the second beat, once
        Assert.Equal(0.2, clicks.Set[1].In, 6);
        Assert.False(clicks.Set[1].Accent);
        sound.PausePhrase();
        Assert.True(clicks.Cancels > 0);
    }

    [Fact]
    public async Task Without_the_metronome_the_video_has_no_clicks()
    {
        var (video, clicks) = (new FakeVideo { IsRunning = true }, new Clicks());
        var sound = new VideoSound(new Synth(), video, clicks);
        var song = Quarters(8, 120);
        sound.SetVideo(new VideoPart(song, 0, Shift: 0));
        await sound.PlayPhraseAsync(song, loop: false);
        _ = sound.PictureWhole;
        Assert.Empty(clicks.Set);
    }

    private sealed class FakeVideo : IVideoPlayer
    {
        public string? Id;
        public bool Started;
        public double Rate = 1;
        public int Seeks;
        public double Time { get; set; }
        public double Duration { get; set; }
        public bool IsRunning { get; set; }
        public event Action<VideoEvent>? Changed;
        public void Load(string id) => Id = id;
        public void Remove() => Id = null;
        public void Place(Rect player, Rect window, bool shown) { }
        public void Play() => Started = true;
        public void Pause() => Started = IsRunning = false;
        public void Seek(double seconds) { Time = seconds; Seeks++; }
        public void SetRate(double rate) => Rate = rate;
        public void Say(VideoEvent happened) => Changed?.Invoke(happened);
    }

    private sealed class Synth : ISoundService
    {
        public bool Playing;
        public double From;
        public Instrument Instrument { get; set; }
        public bool IsLowLatency => true;
        public void Play(IPlayable element) { }
        public void SetBacking(BackingPart? backing) { }
        public Task<byte[]> RenderWavAsync(MusicElement element, BackingPart? backing = null) => Task.FromResult(Array.Empty<byte>());
        public Task PlayPhraseAsync(Phrase phrase, bool loop, double startWhole = 0, bool paused = false, bool? clicks = null)
        {
            (Playing, From) = (true, startWhole);
            return Task.CompletedTask;
        }
        public Task ChangePhraseAsync(Phrase phrase, bool loop, bool paused, bool? clicks) => PlayPhraseAsync(phrase, loop);
        public void PausePhrase() => Playing = false;
        public void ResumePhrase() => Playing = true;
        public void StopPhrase() => Playing = false;
        public void SeekPhrase(double whole) { }
        public Task PlayCountInAsync(double bpm, int beats) => Task.CompletedTask;
        public bool IsPhrasePlaying => Playing;
        public bool IsPhrasePaused => false;
        public double? PhrasePositionWhole => From;
        public double? PictureWhole => From;
    }

    private static Phrase Quarters(int count, int tempo) =>
        new(Enumerable.Range(0, count).Select(i => new PhraseStep(new NoteDuration(1, 4), [new VoicingNote(0, i, 40 + i)])).ToList(), tempo);

    private sealed class Dialogs(string file, JsonElementRepository library) : IDialogService
    {
        public Task<string?> AskTitleAsync(string suggested) => Task.FromResult<string?>(suggested);
        public Task<SavedConstruction?> ShowLibraryAsync() => Task.FromResult(library.LoadAll().FirstOrDefault());
        public Task<string?> PickGuitarProFileAsync() => Task.FromResult<string?>(file);
        public Task<int?> PickTrackAsync(string songTitle, IReadOnlyList<GpTrack> tracks) => Task.FromResult<int?>(0);
        public Task<string?> AskVideoAsync(string songTitle) => Task.FromResult<string?>("M7lc1UVf-VE");
        public Task ShowAboutAsync() => Task.CompletedTask;
    }

    private (MainViewModel, FakeVideo, Synth) App()
    {
        var (video, strings) = (new FakeVideo(), new Synth());
        var vm = new MainViewModel(strings, _library, video: video);
        vm.AttachDialogs(new Dialogs(Path.Combine(_folder, "song.gp"), _library));
        return (vm, video, strings);
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=M7lc1UVf-VE", "M7lc1UVf-VE")]
    [InlineData("https://www.youtube.com/watch?list=PL1&v=M7lc1UVf-VE&t=10s", "M7lc1UVf-VE")]
    [InlineData(" youtu.be/M7lc1UVf-VE?si=abc ", "M7lc1UVf-VE")]
    [InlineData("https://music.youtube.com/watch?v=M7lc1UVf-VE", "M7lc1UVf-VE")]
    [InlineData("https://m.youtube.com/shorts/M7lc1UVf-VE", "M7lc1UVf-VE")]
    [InlineData("https://www.youtube.com/embed/M7lc1UVf-VE", "M7lc1UVf-VE")]
    [InlineData("https://notyoutube.com/watch?v=M7lc1UVf-VE", null)]
    [InlineData("https://www.youtube.com/@someone", null)]
    [InlineData("https://www.youtube.com/watch?v=short", null)]
    [InlineData("", null)]
    public void Finds_the_video_in_a_link(string link, string? id) => Assert.Equal(id, YouTubeLink.VideoId(link));

    [Fact]
    public async Task The_song_waits_for_the_video_and_goes_with_it()
    {
        var (video, strings) = (new FakeVideo(), new Synth());
        var sound = new VideoSound(strings, video);
        var song = Quarters(8, 120); // half a second each
        sound.SetVideo(new VideoPart(song, 0, Shift: 2));
        await sound.PlayPhraseAsync(song, loop: false);
        Assert.False(strings.Playing);
        Assert.True(video.Started);
        Assert.Equal(2, video.Time);
        Assert.Equal(0, sound.PictureWhole); // loading
        Assert.True(sound.IsPhrasePlaying);
        (video.Time, video.IsRunning) = (3, true);
        Assert.Equal(0.5, sound.PhrasePositionWhole!.Value, 6);
        sound.SeekPhrase(1);
        Assert.Equal(4, video.Time, 6);
        video.Time = 6.01;
        _ = sound.PictureWhole;
        Assert.False(sound.IsPhrasePlaying); // the end
    }

    [Fact]
    public async Task A_loop_at_half_speed_stays_in_its_part_of_the_video()
    {
        var video = new FakeVideo { IsRunning = true };
        var sound = new VideoSound(new Synth(), video);
        var song = Quarters(8, 120);
        sound.SetVideo(new VideoPart(song, 0.5, Shift: 1));
        await sound.PlayPhraseAsync(song.Range(2, 3).WithTempo(60), loop: true);
        Assert.Equal(0.5, video.Rate);
        Assert.Equal(2, video.Time, 6);
        video.Time = 3.001; // two quarters of the song later
        Assert.Equal(0, sound.PictureWhole);
        Assert.Equal(2, video.Time, 6);
        Assert.True(sound.IsPhrasePlaying);
    }

    [Fact]
    public void The_shift_can_be_typed_in_but_not_past_the_video()
    {
        var (vm, video, _) = App();
        vm.ImportCommand.Execute(null);
        vm.IsVideoOn = true;
        video.Duration = 200;
        vm.VideoShiftField = "12,5";
        Assert.Equal("+12.50", vm.VideoShiftText);
        vm.VideoShiftField = "−3";
        Assert.Equal("−3.00", vm.VideoShiftText);
        vm.VideoShiftField = "nonsense";
        Assert.Equal("−3.00", vm.VideoShiftField);
        vm.VideoShiftField = "900";
        Assert.Equal("+200.00", vm.VideoShiftText);
    }

    [Fact]
    public void A_video_is_kept_with_its_song_and_taken_away_again()
    {
        var (vm, video, strings) = App();
        Assert.False(vm.CanUseVideo);
        vm.ImportCommand.Execute(null);
        Assert.True(vm.CanUseVideo);
        Assert.False(vm.ShowsVideo);
        vm.IsVideoOn = true;
        Assert.True(vm.ShowsVideo);
        Assert.Equal("M7lc1UVf-VE", video.Id);
        vm.ShiftVideoCommand.Execute("0.05");
        Assert.Equal("+0.05", vm.VideoShiftText);
        vm.SaveCommand.Execute(null);

        var (again, other, _) = App();
        again.LibraryCommand.Execute(null);
        Assert.Equal("M7lc1UVf-VE", other.Id);
        Assert.Equal("+0.05", again.VideoShiftText);
        again.RemoveVideoCommand.Execute(null);
        Assert.Null(other.Id);
        Assert.Null(Assert.Single(_library.LoadAll()).VideoId);

        vm.ClearPhraseCommand.Execute(null); // not a song any more
        Assert.Null(video.Id);
        Assert.False(vm.ShowsVideo);
    }

    [Fact]
    public void The_videos_own_buttons_work_the_song_too()
    {
        var (vm, video, strings) = App();
        vm.ImportCommand.Execute(null);
        vm.IsVideoOn = true;
        video.Say(VideoEvent.Playing);
        Assert.Equal(MainViewModel.PlayState.Playing, vm.PhraseState);
        Assert.False(strings.Playing);
        video.Say(VideoEvent.Paused);
        Assert.Equal(MainViewModel.PlayState.Paused, vm.PhraseState);
        video.Say(VideoEvent.Playing);
        Assert.Equal(MainViewModel.PlayState.Playing, vm.PhraseState);
        vm.IsVideoOn = false; // the strings take over
        Assert.True(strings.Playing);
        Assert.False(video.Started);
        Assert.Equal(MainViewModel.PlayState.Playing, vm.PhraseState);
        vm.IsVideoOn = true;
        Assert.False(strings.Playing);
        Assert.True(video.Started);
        video.Say(VideoEvent.Ended);
        Assert.Equal(MainViewModel.PlayState.Stopped, vm.PhraseState);
    }

    private static string Tempo(int bar, string position, double bpm, bool linear = false) =>
        $"<Automation><Type>Tempo</Type><Linear>{(linear ? "true" : "false")}</Linear><Bar>{bar}</Bar><Position>{position}</Position><Value>{bpm} 2</Value></Automation>";

    private static GuitarProFile WithTempo(string automations, string more = "") => GuitarProFile.FromXml(
        $"<GPIF><Score><Title>T</Title></Score><MasterTrack><Automations>{automations}</Automations>{more}</MasterTrack><Tracks/><MasterBars>"
        + string.Concat(Enumerable.Repeat("<MasterBar><Time>4/4</Time><Bars></Bars></MasterBar>", 4)) + "</MasterBars><Bars/><Voices/><Beats/><Notes/><Rhythms/></GPIF>");

    [Fact]
    public void A_bar_that_changes_tempo_lasts_as_long_as_it_should()
    {
        // two quarters at 120, two at 60: 3 seconds = a steady 80
        Assert.Equal(80, WithTempo(Tempo(0, "0", 120) + Tempo(1, "0.5", 60)).TempoAtBar(1), 3);
        Assert.Equal(80, WithTempo(Tempo(0, "0", 120) + Tempo(1, "1920", 60)).TempoAtBar(1), 3); // in ticks
        var atTheEnd = WithTempo(Tempo(0, "0", 94) + Tempo(1, "3840", 100));
        Assert.Equal(94, atTheEnd.TempoAtBar(1), 6);
        Assert.Equal(100, atTheEnd.TempoAtBar(2), 6);
    }

    [Fact]
    public void A_gradual_change_is_followed()
    {
        var file = WithTempo(Tempo(0, "0", 100, linear: true) + Tempo(2, "0", 200));
        Assert.InRange(file.TempoAtBar(0), 120, 125);
        Assert.InRange(file.TempoAtBar(1), 170, 175);
        Assert.Equal(200, file.TempoAtBar(2), 6);
    }
}
