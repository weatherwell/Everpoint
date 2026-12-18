namespace Everpoint.App.Controls;

/// <summary>
/// How the dots come and go: each one fades in quickly instead of popping up, the one before it fades out a little
/// quicker. The faster the notes follow each other, the shorter both are, so a fast run stays one clear moving dot.
/// Only the arithmetic, with the time given from outside; <see cref="FretboardView"/> draws it.
/// </summary>
public sealed class DotMotion
{
    /// <summary>How long a dot takes to appear and to go when there is time for it.</summary>
    public const double In = 0.14, Out = 0.11;

    /// <summary>Of the time from one change to the next, at most this part is spent on fading.</summary>
    private const double InShare = 0.45, OutShare = 0.3;

    /// <summary>A fade counts as started one frame ago: the dot is there, half lit, the moment its note sounds.</summary>
    private const double HeadStart = 0.016;

    /// <summary>A slide's flight: short and sharp, as a slide is played, but long enough to be seen.</summary>
    public const double Flight = 0.11;

    /// <summary>How visible a faint dot is.</summary>
    public const double Ghost = 0.3;

    public sealed class Shown(FretDot dot)
    {
        public FretDot Dot { get; internal set; } = dot;
        /// <summary>The colour it had before, when the same place now has another degree.</summary>
        public int FromDegree { get; internal set; } = dot.Degree;
        public bool IsLeaving { get; internal set; }
        /// <summary>Where a bend had pushed it when it was last drawn in place: it goes from there.</summary>
        public double Offset { get; set; }

        internal double From, To, Start, Seconds;

        /// <summary>Flying in from this fret (a slide), with the moment and length of the flight.</summary>
        public int? FlyFrom { get; internal set; }
        internal double FlyStart, FlySeconds;

        /// <summary>How far along the flight it is: 0 = at the fret it comes from, 1 = arrived. Sharp: it speeds up and stops dead.</summary>
        public double Flown(double now)
        {
            if (FlyFrom is null || FlySeconds <= 0) return 1;
            var t = Math.Clamp((now - FlyStart) / FlySeconds, 0, 1);
            return t * t * (3 - 2 * t) is var s && t < 1 ? s : 1;
        }

        public bool IsFlying(double now) => FlyFrom is not null && now < FlyStart + FlySeconds;

        /// <summary>0 = just started, 1 = at rest.</summary>
        public double Progress(double now)
        {
            if (Seconds <= 0) return 1;
            var t = Math.Clamp((now - Start) / Seconds, 0, 1);
            return 1 - Math.Pow(1 - t, 3); // quick at first, then gently
        }

        /// <summary>0 = not there, <see cref="Ghost"/> = faint, 1 = in full colour.</summary>
        public double Level(double now) => From + (To - From) * Progress(now);

        public bool IsMoving(double now) => Seconds > 0 && now < Start + Seconds || IsFlying(now);
        internal bool Appears => From == 0;

        /// <summary>It grows a little as it appears.</summary>
        public double Scale(double now) => Appears && !IsLeaving ? 0.8 + 0.2 * Progress(now) : 1;
    }

    private readonly Dictionary<(int, int), Shown> _shown = [];
    private double _changed = double.NegativeInfinity, _pace = double.PositiveInfinity; // the last change, and the time between it and the one before

    /// <summary>What there is to draw, those that go first (the new ones lie over them).</summary>
    public IEnumerable<Shown> Dots => _shown.Values.Where(d => d.IsLeaving).Concat(_shown.Values.Where(d => !d.IsLeaving));

    public Shown? At(int stringIndex, int fret) => _shown.GetValueOrDefault((stringIndex, fret));

    /// <summary>Other dots from now on.</summary>
    /// <param name="animate">False: they are simply there (the first time the neck is shown).</param>
    /// <returns>How long the longest fade takes, in seconds.</returns>
    public double Update(IReadOnlyList<FretDot>? dots, double now, bool animate = true)
    {
        Tidy(now);
        var next = new Dictionary<(int, int), FretDot>();
        foreach (var dot in dots ?? [])
            if (!dot.IsGhost || !next.ContainsKey((dot.StringIndex, dot.Fret))) next[(dot.StringIndex, dot.Fret)] = dot;

        var same = next.Count == _shown.Values.Count(d => !d.IsLeaving)
                   && next.All(n => _shown.TryGetValue(n.Key, out var d) && !d.IsLeaving && d.Dot == n.Value);
        if (same) return 0; // the same note again: nothing to fade, and no change to count the pace by

        if (now - _changed > 0.02) (_pace, _changed) = (now - _changed, now); // sooner: one change told in two steps
        var (into, away) = animate ? (Math.Min(In, _pace * InShare), Math.Min(Out, _pace * OutShare)) : (0, 0);
        foreach (var (key, dot) in next)
        {
            var target = dot.IsGhost ? Ghost : 1;
            if (!_shown.TryGetValue(key, out var d))
            {
                d = _shown[key] = new Shown(dot);
                if (animate && dot is { SlideFrom: { } from, IsGhost: false } && from != dot.Fret && from > 0)
                {
                    // a slide: the finger goes from there to here, the dot with it, in full colour all the way
                    var flight = Math.Min(Flight, Math.Max(0.05, _pace * 0.5));
                    (d.FlyFrom, d.FlyStart, d.FlySeconds) = (from, now, flight);
                    Move(d, 1, target, 0, now);
                    _shown.Remove((dot.StringIndex, from)); // the finger has left it: no second dot fading there
                    continue;
                }
                Move(d, 0, target, into, now);
                continue;
            }
            if (d.Dot == dot && !d.IsLeaving) continue;
            var level = d.Level(now);
            d.FromDegree = d.Dot.Degree;
            (d.Dot, d.IsLeaving) = (dot, false);
            Move(d, level, target, into, now);
        }
        foreach (var (key, d) in _shown.Where(s => !next.ContainsKey(s.Key)).ToList())
        {
            if (d.IsLeaving) continue;
            if (away <= HeadStart) { _shown.Remove(key); continue; }
            var level = d.Level(now);
            d.IsLeaving = true;
            d.FromDegree = d.Dot.Degree;
            Move(d, level, 0, away, now);
        }
        return Math.Max(into, away);
    }

    public bool IsMoving(double now) => _shown.Values.Any(d => d.IsMoving(now));

    /// <summary>Forgets the dots that have faded out.</summary>
    public void Tidy(double now)
    {
        foreach (var (key, d) in _shown.Where(s => s.Value.IsLeaving && !s.Value.IsMoving(now)).ToList()) _shown.Remove(key);
    }

    private static void Move(Shown d, double from, double to, double seconds, double now) =>
        (d.From, d.To, d.Seconds, d.Start) = (from, to, seconds, now - HeadStart);
}
