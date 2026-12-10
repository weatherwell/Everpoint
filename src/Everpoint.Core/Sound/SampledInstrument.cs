using System.Text;
using Everpoint.Core.Localization;
using Everpoint.Core.Model;
using Everpoint.Core.Services;

namespace Everpoint.Core.Sound;

/// <summary>
/// A real guitar: recordings of every string at every fret, played by the sfizz sampler.
/// The SFZ map gives each string its own MIDI channel; sfizz takes one channel, so every string gets its own
/// sampler loaded with only that string's regions — a note sounds with the timbre of the string it is played on.
/// Bends and vibrato move the pitch wheel (the map is loaded with a ±1 octave bend range).
/// </summary>
public sealed class SampledInstrument : Instrument
{
    private const int Block = 128;
    private readonly string _nameKey;
    private readonly string _sfzPath;
    private readonly IntPtr[] _synths = new IntPtr[7]; // 0 = "any string" map, 1…6 = low E … high E
    private readonly object _sync = new();

    private readonly bool _byString; // the map gives each string its own MIDI channel (otherwise one map for all strings)

    private readonly float _gain;

    private SampledInstrument(string nameKey, string sfzPath, float gain)
    {
        _nameKey = nameKey;
        _sfzPath = sfzPath;
        _gain = gain;
        _byString = File.ReadAllText(sfzPath).Contains("lochan=", StringComparison.Ordinal);
    }

    public override string Id => _nameKey;
    public override string Name => Loc.Get($"Instrument_{_nameKey}");
    public override string Description => Loc.Get($"InstrumentInfo_{_nameKey}");

    /// <summary>How long a note may ring after its own length (the recordings last 7–8 s; the tail is enough).</summary>
    public override double RingSeconds => 3.5;

    /// <summary>Recordings differ in level (a driven amp is loud); each tone has its own gain to sit with the others.</summary>
    public override float Volume => _gain;

    // the gain is for the quiet recordings, a dead note is not one of them
    protected override float ThumpVolume => 0.4f;

    /// <summary>The recorded tones that are installed: sampler library present and the sample folders found.</summary>
    public static IReadOnlyList<Instrument> Installed()
    {
        if (!Sfizz.IsAvailable) return [];
        var list = new List<Instrument>();
        (string Key, string Folder, string Map, float Gain)[] tones =
        [
            ("SteelSampled", "meta-steel-guitar", "meta-steel-guitar.sfz", 7f),                       // Meta Open Sound, CC0
            ("NylonSampled", "meta-nylon-guitar", "meta-nylon-guitar.sfz", 7f),                       // Meta Open Sound, CC0
            ("CleanSampled", "karoryfer-black-and-green", "Programs/04-green_twang.sfz", 6f),         // Karoryfer, Gretsch, CC0
            ("OverdriveSampled", "freepats-fsbs-dist2", "EGuitarFSBS-dist2 bridge 20220911.sfz", 2f), // FreePats, Fender, CC0
        ];
        foreach (var (key, folder, map, gain) in tones)
            if (SampleLibrary.Find(folder, map) is { } sfz)
                list.Add(new SampledInstrument(key, sfz, gain));
        return list;
    }

    public override float[] Pluck(double frequency, Random random, Articulation? articulation = null, double noteSeconds = 0,
        PluckOptions? options = null) => Pluck(frequency, random, articulation, noteSeconds, options, -1);

    public override float[] Pluck(double frequency, Random random, Articulation? articulation, double noteSeconds,
        PluckOptions? options, int stringIndex)
    {
        var o = options ?? PluckOptions.Normal;
        var exact = 69 + 12 * Math.Log2(frequency / 440.0);
        var note = (int)Math.Round(exact);
        var detune = exact - note; // harmonics and odd tunings: the rest goes to the pitch wheel
        var velocity = Math.Clamp((int)Math.Round(88 * o.Volume), 1, 127);
        var rate = WaveRenderer.SampleRate;
        var seconds = o.StopsAt is { } stop
            ? Math.Max(stop, 0.05) + 0.05                       // damped at its length: render just past it
            : Math.Max(RingSeconds, noteSeconds + 0.3);          // rings out
        var frames = (int)(rate * seconds);
        var output = new float[frames];

        lock (_sync)
        {
            var synth = Synth(_byString && stringIndex is >= 0 and < 6 ? stringIndex + 1 : 0);
            Sfizz.AllSoundOff(synth);
            Sfizz.PitchWheel(synth, 0, (float)(detune / 12));
            Sfizz.NoteOn(synth, 0, note, velocity);
            var left = new float[Block];
            var right = new float[Block];
            unsafe
            {
                fixed (float* l = left, r = right)
                {
                    var channels = stackalloc float*[2] { l, r };
                    for (var start = 0; start < frames; start += Block)
                    {
                        if (articulation is { IsNone: false })
                            Sfizz.PitchWheel(synth, 0, (float)((detune + articulation.ShiftAt(start / (double)rate, noteSeconds)) / 12));
                        Sfizz.RenderBlock(synth, channels, 2, Block);
                        var n = Math.Min(Block, frames - start);
                        for (var i = 0; i < n; i++) output[start + i] = (left[i] + right[i]) * 0.5f;
                    }
                }
            }
            Sfizz.AllSoundOff(synth);
        }

        // The recordings start with a little "pre-noise" before the pluck: start the note right at its attack,
        // so it sounds on the beat and very short notes (fast legato runs) aren't swallowed.
        var onset = Onset(output, rate);
        if (onset > 0)
        {
            Array.Copy(output, onset, output, 0, frames - onset);
            Array.Clear(output, frames - onset, onset);
        }

        // palm mute and soft styles: darker and shorter than the plain recording
        if (o.Brightness < 0.99) LowPass(output, 800 + 6000 * o.Brightness);
        if (o.MaxFeedback < 0.999)
        {
            var decay = 1 - (1 - o.MaxFeedback) * 0.02; // the stronger the damping, the faster it dies away
            var g = 1f;
            for (var i = 0; i < frames; i++) { output[i] *= g; g *= (float)decay; }
        }
        var fade = Math.Min(frames, rate / 20); // the cut-off tail fades instead of clicking
        for (var i = 0; i < fade; i++) output[frames - 1 - i] *= i / (float)fade;
        for (var i = 0; i < frames; i++) output[i] *= Volume;
        return output;
    }

    /// <summary>Where the attack starts: the first sample above a fifth of the early peak (within 80 ms), minus 1 ms.</summary>
    private static int Onset(float[] samples, int rate)
    {
        var window = Math.Min(samples.Length, rate * 80 / 1000);
        var peak = 0f;
        for (var i = 0; i < window; i++) peak = Math.Max(peak, Math.Abs(samples[i]));
        if (peak <= 0) return 0;
        for (var i = 0; i < window; i++)
            if (Math.Abs(samples[i]) > peak * 0.2f) return Math.Max(0, i - rate / 1000);
        return 0;
    }

    /// <summary>The sampler for one string (loaded on first use and kept), or for "any string" (index 0).</summary>
    /// <summary>
    /// Loads the recordings of every string now (a fraction of a second each) instead of on the first note,
    /// so the first notes of a phrase being played don't make the sound stutter.
    /// </summary>
    public void Preload()
    {
        lock (_sync)
        {
            if (_byString) for (var i = 1; i <= 6; i++) Synth(i);
            else Synth(0);
        }
    }

    private IntPtr Synth(int index)
    {
        if (_synths[index] != IntPtr.Zero) return _synths[index];
        var synth = Sfizz.CreateSynth();
        Sfizz.SetSampleRate(synth, WaveRenderer.SampleRate);
        Sfizz.SetSamplesPerBlock(synth, Block);
        Sfizz.EnableFreewheeling(synth); // offline rendering: load samples fully instead of streaming them
        var text = StringMap(File.ReadAllText(_sfzPath), index + 1);
        if (!Sfizz.LoadString(synth, _sfzPath, text) || Sfizz.RegionCount(synth) == 0)
            Logger.Warn($"Sampler: nothing loaded for channel {index + 1} of {_sfzPath}");
        return _synths[index] = synth;
    }

    /// <summary>
    /// The SFZ text with only the regions of one MIDI channel (one string), its channel limits removed, and a
    /// ±1 octave pitch-bend range so bends of up to 1½ tones and vibrato fit.
    /// </summary>
    public static string StringMap(string sfz, int channel)
    {
        var byChannel = sfz.Contains("lochan=", StringComparison.Ordinal); // otherwise one map serves every string
        var output = new StringBuilder();
        var keep = true;
        foreach (var raw in sfz.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (byChannel && line.StartsWith("<master>", StringComparison.Ordinal))
            {
                keep = line.Contains($"lochan={channel} ", StringComparison.Ordinal) || line.EndsWith($"lochan={channel}", StringComparison.Ordinal)
                       || line.Contains($"lochan={channel}\t", StringComparison.Ordinal);
                if (keep) output.AppendLine("<master>");
                continue;
            }
            if (line.StartsWith("<global>", StringComparison.Ordinal))
            {
                output.AppendLine(line);
                output.AppendLine("bend_up=1200 bend_down=-1200");
                continue;
            }
            if (keep) output.AppendLine(line);
        }
        return output.ToString();
    }
}

/// <summary>Where recorded instruments are installed: next to the app, inside a macOS bundle, or in the user's data folder.</summary>
public static class SampleLibrary
{
    public static IEnumerable<string> Folders
    {
        get
        {
            var app = AppContext.BaseDirectory;
            yield return Path.Combine(app, "Samples");
            yield return Path.GetFullPath(Path.Combine(app, "..", "Resources", "Samples")); // Everpoint.app/Contents/Resources
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Everpoint", "Samples");
        }
    }

    /// <summary>Full path of an instrument's SFZ map, or null when it is not installed anywhere.</summary>
    public static string? Find(string folder, string sfzFile) =>
        Folders.Select(f => Path.Combine(f, folder, sfzFile)).FirstOrDefault(File.Exists);
}
