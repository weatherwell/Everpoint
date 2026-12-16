using Everpoint.Core.Contracts;
using Everpoint.Core.Import;
using Everpoint.Core.Model;

namespace Everpoint.Core.Export;

/// <summary>
/// Standard MIDI files (type 1) for a DAW or a notation program: a phrase or song with its tempo changes and time
/// signatures, your part on its own track and, for a song, every other track (bass, drums on channel 10, guitars,
/// melody) on tracks of their own. Scales, chords and intervals are written as they are played.
/// </summary>
public static class MidiExport
{
    public const int TicksPerQuarter = 480;
    private const int TicksPerWhole = TicksPerQuarter * 4;
    private const int DrumChannel = 9;

    /// <summary>General MIDI programs for the guitar tones.</summary>
    public static int ProgramFor(Sound.Instrument instrument) => instrument switch
    {
        Sound.NylonGuitar => 24,
        Sound.SteelAcoustic => 25,
        Sound.CleanElectric => 27,
        Sound.OverdriveElectric => 29,
        Sound.DistortionElectric => 30,
        Sound.SynthLead => 81,
        Sound.BassGuitar => 33,
        _ => 25,
    };

    /// <summary>A phrase (or a whole imported track) with the song's other parts, if any.</summary>
    public static byte[] FromPhrase(Phrase phrase, string name, int program, IReadOnlyList<BackingTrack>? band = null)
    {
        var tracks = new List<List<Event>> { Conductor(phrase, name) };

        var main = new List<Event> { Meta(0, 0x03, Text(name)), Program(0, 0, program) };
        var starts = phrase.StepStarts();
        var steps = phrase.Steps;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.IsRest || step.Tied) continue;
            var last = i;
            while (last + 1 < steps.Count && steps[last + 1].Tied) last++;
            var from = Ticks(starts[i]);
            var to = Ticks(starts[last] + steps[last].Duration.Value);
            foreach (var note in step.Notes)
            {
                if (note.Style?.Dead == true) continue; // a muted "x" has no pitch
                var end = note.Style?.Staccato == true ? from + (to - from) / 2 : to;
                Note(main, 0, from, end, Sounding(note.Midi, note.Style), Velocity(note.Style));
                if (note.Style?.Harmonic == HarmonicKind.Semi) Note(main, 0, from, end, note.Midi, Velocity(note.Style)); // both are heard
            }
        }
        tracks.Add(main);

        var channel = 1;
        foreach (var part in band ?? [])
        {
            var drums = part.Kind == BackingKind.Drums;
            var ch = drums ? DrumChannel : channel;
            if (!drums && ++channel == DrumChannel) channel++;
            if (ch > 15) continue; // out of channels: a very big band
            var events = new List<Event> { Meta(0, 0x03, Text(part.Name)) };
            if (!drums) events.Add(Program(0, ch, part.Kind switch
            {
                BackingKind.Bass => 33,
                BackingKind.Guitar => program,
                _ => 81,
            }));
            foreach (var hit in part.Hits)
            {
                var from = Ticks(hit.StartWhole);
                Note(events, ch, from, Math.Max(from + 1, Ticks(hit.StartWhole + hit.LengthWhole)), Sounding(hit.Midi, hit.Style), Velocity(hit.Style));
            }
            tracks.Add(events);
        }
        return Write(tracks);
    }

    /// <summary>A scale, chord, interval or note: written exactly as the app plays it (at 120 BPM).</summary>
    public static byte[] FromElement(MusicElement element, string name, int program)
    {
        var recorder = new Recorder();
        element.Play(recorder);
        var conductor = new List<Event>
        {
            Meta(0, 0x03, Text(name)),
            Meta(0, 0x51, [0x07, 0xA1, 0x20]), // 500 000 µs a quarter = 120 BPM
            Meta(0, 0x58, [4, 2, 24, 8]),
        };
        var main = new List<Event> { Meta(0, 0x03, Text(name)), Program(0, 0, program) };
        foreach (var (startMs, holdMs, midi) in recorder.Notes)
        {
            var from = startMs * TicksPerQuarter / 500;
            Note(main, 0, from, from + Math.Max(1, holdMs * TicksPerQuarter / 500), midi, 96);
        }
        return Write([conductor, main]);
    }

    // ---- The conductor track: name, tempo changes and time signatures at the bars where they change ----

    private static List<Event> Conductor(Phrase phrase, string name)
    {
        var events = new List<Event> { Meta(0, 0x03, Text(name)) };
        var bars = phrase.Bars is { Count: > 0 } b ? b : null;
        var count = bars?.Count ?? Math.Max(1, phrase.BarCount);
        var at = 0.0;
        double? tempo = null;
        (int, int)? meter = null;
        for (var i = 0; i < count; i++)
        {
            var (num, den) = bars is null ? (phrase.BeatsPerBar, 4) : (bars[i].Numerator, bars[i].Denominator);
            var tick = Ticks(at);
            if (meter != (num, den))
            {
                meter = (num, den);
                events.Add(Meta(tick, 0x58, [(byte)num, (byte)Math.Log2(den), 24, 8]));
            }
            var bpm = phrase.TempoAt(at);
            if (tempo is not { } t || Math.Abs(t - bpm) > 1e-6)
            {
                tempo = bpm;
                var micros = (int)Math.Round(60_000_000 / bpm);
                events.Add(Meta(tick, 0x51, [(byte)(micros >> 16), (byte)(micros >> 8), (byte)micros]));
            }
            if (bars?[i].Section is { Length: > 0 } section) events.Add(Meta(tick, 0x06, Text(section))); // a marker
            at += bars is null ? phrase.BarLength : bars[i].Length;
        }
        return events;
    }

    // ---- Events and the file format ----

    /// <summary>One event at a tick; <see cref="Order"/> puts note-offs before note-ons at the same tick.</summary>
    private sealed record Event(long Tick, int Order, byte[] Data);

    private static long Ticks(double whole) => (long)Math.Round(whole * TicksPerWhole);

    private static int Sounding(int midi, NoteStyle? style) => midi + (style?.HarmonicShift ?? 0);

    private static int Velocity(NoteStyle? style) =>
        style is null ? 96 : style.Accent > 0 ? 120 : style.PalmMute ? 80 : style is { Legato: true, SlideFrom: not 0 } ? 72 : style.Legato ? 84 : 96;

    private static void Note(List<Event> events, int channel, long from, long to, int midi, int velocity)
    {
        if (midi is < 0 or > 127) return;
        events.Add(new Event(from, 2, [(byte)(0x90 | channel), (byte)midi, (byte)velocity]));
        events.Add(new Event(to, 1, [(byte)(0x80 | channel), (byte)midi, 0]));
    }

    private static Event Program(long tick, int channel, int program) =>
        new(tick, 0, [(byte)(0xC0 | channel), (byte)Math.Clamp(program, 0, 127)]);

    private static Event Meta(long tick, byte type, byte[] data) =>
        new(tick, 0, [0xFF, type, .. VarLength(data.Length), .. data]);

    private static byte[] Text(string text) => System.Text.Encoding.UTF8.GetBytes(text);

    private static byte[] Write(List<List<Event>> tracks)
    {
        using var ms = new MemoryStream();
        ms.Write("MThd"u8);
        BigEndian(ms, 6, 4);
        BigEndian(ms, 1, 2);                  // type 1: tracks played together
        BigEndian(ms, tracks.Count, 2);
        BigEndian(ms, TicksPerQuarter, 2);
        foreach (var track in tracks)
        {
            using var body = new MemoryStream();
            long now = 0;
            foreach (var e in track.OrderBy(e => e.Tick).ThenBy(e => e.Order))
            {
                body.Write(VarLength((int)(e.Tick - now)));
                body.Write(e.Data);
                now = e.Tick;
            }
            body.Write([0x00, 0xFF, 0x2F, 0x00]); // end of track
            ms.Write("MTrk"u8);
            BigEndian(ms, (int)body.Length, 4);
            body.WriteTo(ms);
        }
        return ms.ToArray();
    }

    private static void BigEndian(Stream s, int value, int bytes)
    {
        for (var i = bytes - 1; i >= 0; i--) s.WriteByte((byte)(value >> (8 * i)));
    }

    private static byte[] VarLength(int value)
    {
        var bytes = new List<byte> { (byte)(value & 0x7F) };
        while ((value >>= 7) > 0) bytes.Insert(0, (byte)(0x80 | (value & 0x7F)));
        return [.. bytes];
    }

    /// <summary>Catches what an element plays, as notes in milliseconds.</summary>
    private sealed class Recorder : IAudioPlayer
    {
        private long _cursor;
        public List<(long StartMs, long HoldMs, int Midi)> Notes { get; } = [];

        public void PlayTone(double frequency, int durationMs) => Add([frequency], durationMs, durationMs);
        public void PlayTogether(IEnumerable<double> frequencies, int durationMs) => Add(frequencies, durationMs, durationMs);

        public void PlayNotes(IReadOnlyList<PlayedNote> notes, int durationMs)
        {
            foreach (var n in notes) Notes.Add((_cursor, n.HoldMs, Midi(n.Frequency)));
            _cursor += durationMs;
        }

        public void Rest(int durationMs) => _cursor += durationMs;

        private void Add(IEnumerable<double> frequencies, int holdMs, int advanceMs)
        {
            foreach (var f in frequencies) Notes.Add((_cursor, holdMs, Midi(f)));
            _cursor += advanceMs;
        }

        private static int Midi(double frequency) => (int)Math.Round(69 + 12 * Math.Log2(frequency / 440));
    }
}
