using System.Buffers.Text;
using System.IO.Compression;
using Everpoint.Core.Exceptions;
using Everpoint.Core.Model;

namespace Everpoint.Core.Export;

/// <summary>What a link carries: the phrase (with its title), the tuning its frets are for, and the tone it was made with.</summary>
public sealed record SharedPhrase(Phrase Phrase, IReadOnlyList<int> Tuning, string? Tone);

/// <summary>
/// A whole phrase as a short piece of text for the end of a link: nothing is stored anywhere, the link is the phrase.
/// Every kind of value is written together (all lengths, then all strings, then all frets…), which packs far better than
/// note by note. What comes back is somebody else's text: it is read with limits, and anything odd gives null.
/// </summary>
public static class PhraseLink
{
    /// <summary>What the part of the address after # starts with.</summary>
    public const string Prefix = "#p=";

    /// <summary>The longest text made. A riff takes 100–300, a piece of twenty bars up to 400; a longer link is no pleasure in a chat.</summary>
    public const int MaxLength = 600;

    /// <summary>The longest text for a piece of the Community catalogue, which is fetched by its number: a whole guitar part.</summary>
    public const int MaxPublished = 7000;

    private const byte Version = 1;
    private const int MaxRead = 8000, MaxUnpacked = 64 * 1024, MaxSteps = 4000, MaxText = 120, LastFret = 24;
    private const double MaxSeconds = 1800;

    // a step's first byte: which of the phrase's lengths, then the flags
    private const int Tied = 64, Styled = 128, MaxDurations = 64;

    /// <summary>The text for a phrase, or null when it is longer than <paramref name="max"/> or has something a link can't say.</summary>
    public static string? Write(Phrase phrase, IReadOnlyList<int> tuning, string? tone, int max = MaxLength) =>
        Pack(phrase, tuning, tone) is { } text && text.Length <= max && Read(Prefix + text) is not null ? text : null; // never a link that won't open

    internal static string? Pack(Phrase phrase, IReadOnlyList<int> tuning, string? tone)
    {
        var durations = phrase.Steps.Select(s => s.Duration).Distinct().ToList();
        var styles = phrase.Steps.SelectMany(s => s.Notes).Select(Playing).Distinct().ToList();
        styles.Remove(Plain);
        styles.Insert(0, Plain);
        if (phrase.IsEmpty || phrase.Steps.Count > MaxSteps || tuning.Count > 8 || durations.Count > MaxDurations || styles.Count > 255) return null;

        using var bytes = new MemoryStream();
        using var w = new BinaryWriter(bytes);
        w.Write((byte)tuning.Count);
        foreach (var midi in tuning) w.Write((byte)midi);
        w.Write(Short(tone));
        w.Write(Short(phrase.Title));
        w.Write7BitEncodedInt(phrase.Tempo);
        w.Write((byte)phrase.BeatsPerBar);

        // equal bars in a row are written once, with their number
        var bars = new List<(PhraseBar Bar, int Count)>();
        foreach (var bar in phrase.Bars ?? [])
            if (bars.Count > 0 && bars[^1].Bar == bar) bars[^1] = (bar, bars[^1].Count + 1);
            else bars.Add((bar, 1));
        w.Write7BitEncodedInt(bars.Count);
        foreach (var (bar, count) in bars)
        {
            w.Write7BitEncodedInt(count);
            w.Write7BitEncodedInt(bar.Numerator);
            w.Write7BitEncodedInt(bar.Denominator);
            w.Write(Short(bar.Section));
            w.Write7BitEncodedInt((int)Math.Round(bar.TempoScale * 1000));
        }

        w.Write((byte)durations.Count);
        foreach (var d in durations)
        {
            w.Write7BitEncodedInt(d.Numerator);
            w.Write7BitEncodedInt(d.Denominator);
        }
        w.Write((byte)(styles.Count - 1));
        foreach (var (style, technique) in styles.Skip(1)) WriteStyle(w, style, technique);

        var steps = phrase.Steps;
        w.Write7BitEncodedInt(steps.Count);
        foreach (var s in steps)
            w.Write((byte)(durations.IndexOf(s.Duration) | (s.Tied ? Tied : 0) | (s.Notes.Any(n => Playing(n) != Plain) ? Styled : 0)));
        foreach (var s in steps) w.Write((byte)s.Notes.Sum(n => 1 << n.StringIndex));
        foreach (var n in steps.SelectMany(InOrder)) w.Write((byte)n.Fret);
        foreach (var s in steps.Where(s => s.Notes.Any(n => Playing(n) != Plain)))
            foreach (var n in InOrder(s)) w.Write((byte)styles.IndexOf(Playing(n)));
        w.Flush();

        using var packed = new MemoryStream();
        packed.WriteByte(Version);
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) deflate.Write(bytes.ToArray());
        return Base64Url.EncodeToString(packed.ToArray());
    }

    /// <summary>The phrase in an address's part after #, or null: none there, cut off on the way, or made by hand.</summary>
    public static SharedPhrase? Read(string? fragment)
    {
        if (fragment is null || !fragment.StartsWith(Prefix, StringComparison.Ordinal) || fragment.Length > MaxRead) return null;
        try
        {
            var packed = Base64Url.DecodeFromChars(fragment.AsSpan(Prefix.Length));
            if (packed.Length < 2 || packed[0] != Version) return null;
            using var deflate = new DeflateStream(new MemoryStream(packed, 1, packed.Length - 1), CompressionMode.Decompress);
            var bytes = new byte[MaxUnpacked];
            var length = deflate.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
            return length == bytes.Length ? null : Unpack(new BinaryReader(new MemoryStream(bytes, 0, length)));
        }
        catch (Exception ex) when (ex is FormatException or IOException or InvalidDataException or ArgumentException or EverpointException or OverflowException)
        {
            return null;
        }
    }

    private static SharedPhrase Unpack(BinaryReader r)
    {
        var tuning = new int[In(r.ReadByte(), 1, 8)];
        for (var i = 0; i < tuning.Length; i++) tuning[i] = In(r.ReadByte(), 12, 100);
        var tone = Text(r);
        var title = Text(r);
        var tempo = In(r.Read7BitEncodedInt(), 20, 400);
        var beats = In(r.ReadByte(), 2, 12);

        var bars = new List<PhraseBar>();
        for (var kinds = In(r.Read7BitEncodedInt(), 0, MaxSteps); kinds > 0; kinds--)
        {
            var count = In(r.Read7BitEncodedInt(), 1, MaxSteps);
            var bar = new PhraseBar(In(r.Read7BitEncodedInt(), 1, 64), In(r.Read7BitEncodedInt(), 1, 64), Text(r), In(r.Read7BitEncodedInt(), 100, 10_000) / 1000.0);
            if (bars.Count + count > MaxSteps) throw new FormatException();
            bars.AddRange(Enumerable.Repeat(bar, count));
        }

        var durations = new NoteDuration[In(r.ReadByte(), 1, MaxDurations)];
        for (var i = 0; i < durations.Length; i++)
        {
            durations[i] = new NoteDuration(In(r.Read7BitEncodedInt(), 1, 1024), In(r.Read7BitEncodedInt(), 1, 1024));
            // the lengths music has; others could make sums of them overflow
            if (durations[i].Value > 16 || 13440 % durations[i].Denominator != 0) throw new FormatException();
        }
        var styles = new (NoteStyle? Style, Articulation? Technique)[r.ReadByte() + 1];
        for (var i = 1; i < styles.Length; i++) styles[i] = ReadStyle(r);

        var heads = r.ReadBytes(In(r.Read7BitEncodedInt(), 1, MaxSteps));
        var strings = r.ReadBytes(heads.Length);
        if (strings.Length != heads.Length) throw new FormatException();
        var notes = new List<VoicingNote>[heads.Length];
        for (var i = 0; i < heads.Length; i++)
        {
            notes[i] = [];
            for (var s = 0; s < 8; s++)
                if ((strings[i] & 1 << s) != 0)
                {
                    if (s >= tuning.Length) throw new FormatException();
                    var fret = In(r.ReadByte(), 0, LastFret);
                    notes[i].Add(new VoicingNote(s, fret, tuning[s] + fret));
                }
        }
        var steps = new List<PhraseStep>();
        for (var i = 0; i < heads.Length; i++)
        {
            if ((heads[i] & Styled) != 0)
                notes[i] = [.. notes[i].Select(n => styles[In(r.ReadByte(), 0, styles.Length - 1)] is var (style, technique) ? n with { Style = style, Technique = technique } : n)];
            steps.Add(new PhraseStep(durations[In(heads[i] & MaxDurations - 1, 0, durations.Length - 1)], [], (heads[i] & Tied) != 0).WithNotes(notes[i]));
        }
        // nobody writes half an hour by hand, but a forged link could ask for days of sound
        if (steps.Sum(s => s.Duration.Value) * 240 / tempo / Math.Min(1, bars.Select(b => b.TempoScale).DefaultIfEmpty(1).Min()) > MaxSeconds) throw new FormatException();
        return new SharedPhrase(new Phrase(steps, tempo, beats, bars.Count == 0 ? null : bars, title), tuning, tone);
    }

    // ---- How a note is played ----

    private static readonly StyleKey Plain = new(null, null);

    private static StyleKey Playing(VoicingNote n) =>
        new(n.Style == new NoteStyle() ? null : n.Style, n.Technique is { IsNone: false } t ? t : null);

    private static void WriteStyle(BinaryWriter w, NoteStyle? style, Articulation? technique)
    {
        var s = style ?? new NoteStyle();
        w.Write((byte)((s.LetRing ? 1 : 0) | (s.PalmMute ? 2 : 0) | (s.Dead ? 4 : 0) | (s.Staccato ? 8 : 0) | (s.Legato ? 16 : 0) | (technique is null ? 0 : 32)));
        w.Write((sbyte)Math.Clamp(Math.Round(s.SlideFrom * 4), -127, 127));
        w.Write((sbyte)Math.Clamp(s.HarmonicShift, -127, 127));
        w.Write((byte)((Math.Sign(s.Accent) + 1) * 3 + Math.Sign(s.SlideOut) + 1 | Math.Clamp(s.Finger, 0, NoteStyle.Thumb) << 4)); // the finger above
        w.Write((byte)s.Harmonic);
        if (technique is null) return;
        w.Write((byte)((technique.Release ? 1 : 0) | (technique.Vibrato ? 2 : 0) | Math.Clamp(technique.BendSemitones, 0, 15) << 2));
        var curve = technique.Curve?.Take(60).ToList() ?? [];
        w.Write((byte)curve.Count);
        foreach (var p in curve)
        {
            w.Write((byte)Math.Round(Math.Clamp(p.Position, 0, 1) * 200));
            w.Write((byte)Math.Round(Math.Clamp(p.Semitones, 0, 12) * 20));
        }
    }

    private static (NoteStyle?, Articulation?) ReadStyle(BinaryReader r)
    {
        int flags = r.ReadByte(), slide = r.ReadSByte(), shift = In(r.ReadSByte(), -48, 48), packed = r.ReadByte(), signs = In(packed & 15, 0, 8), finger = In(packed >> 4, 0, NoteStyle.Thumb), kind = r.ReadByte();
        if (!Enum.IsDefined((HarmonicKind)kind)) throw new FormatException();
        var style = new NoteStyle((flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0, (flags & 16) != 0,
            In(slide, -96, 96) / 4.0, shift, signs / 3 - 1, signs % 3 - 1, (HarmonicKind)kind, finger);
        Articulation? technique = null;
        if ((flags & 32) != 0)
        {
            int bend = r.ReadByte(), count = In(r.ReadByte(), 0, 60);
            var curve = new List<BendPoint>();
            for (; count > 0; count--) curve.Add(new BendPoint(In(r.ReadByte(), 0, 200) / 200.0, In(r.ReadByte(), 0, 240) / 20.0));
            technique = new Articulation(In(bend >> 2, 0, 12), (bend & 1) != 0, (bend & 2) != 0, curve.Count == 0 ? null : curve);
        }
        return (style == new NoteStyle() ? null : style, technique);
    }

    /// <summary>Equal when the notes sound alike; a bend's curve is compared point by point, which a record doesn't do.</summary>
    private readonly record struct StyleKey(NoteStyle? Style, Articulation? Technique)
    {
        public bool Equals(StyleKey other) => Style == other.Style && Same(Technique, other.Technique);

        public override int GetHashCode() => HashCode.Combine(Style, Technique?.BendSemitones, Technique?.Release, Technique?.Vibrato, Technique?.Curve?.Count);

        private static bool Same(Articulation? a, Articulation? b) =>
            a is null || b is null ? a is null && b is null : a with { Curve = null } == b with { Curve = null } && (a.Curve ?? []).SequenceEqual(b.Curve ?? []);
    }

    // ---- Small helpers ----

    private static IEnumerable<VoicingNote> InOrder(PhraseStep step) => step.Notes.OrderBy(n => n.StringIndex);

    private static string Short(string? text) => text is null ? "" : text.Length <= MaxText ? text : text[..MaxText];

    private static string? Text(BinaryReader r)
    {
        var text = new string([.. r.ReadString().Where(c => !char.IsControl(c))]).Trim();
        return text.Length == 0 ? null : Short(text);
    }

    private static int In(int value, int min, int max) => value >= min && value <= max ? value : throw new FormatException();
}
