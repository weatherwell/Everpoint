namespace Everpoint.Core.Model;

/// <summary>Finds the chord that a set of notes spells (if any).</summary>
public static class ChordRecognizer
{
    private static readonly IReadOnlyList<ChordExtension[]> ExtensionSets = BuildExtensionSets();

    /// <summary>
    /// The chord whose notes are exactly <paramref name="pitchClasses"/>. The bass note is tried as the root
    /// first, then the other notes (an inversion: "C/E"). Simpler chords (fewer extensions) win.
    /// The other notes are tried upwards from the bass, so a chord moved along the neck is read the same way.
    /// </summary>
    public static Chord? Identify(IReadOnlyCollection<int> pitchClasses, int bass)
    {
        var target = pitchClasses.Select(NoteNames.Mod12).ToHashSet();
        if (target.Count < 3) return null; // one or two notes are not a chord

        var roots = new[] { bass }.Concat(target.Where(pc => pc != bass).OrderBy(pc => NoteNames.Mod12(pc - bass)));
        foreach (var root in roots)
            foreach (var extensions in ExtensionSets)
                foreach (var quality in Enum.GetValues<ChordQuality>())
                {
                    Chord chord;
                    try { chord = new Chord(root, quality, extensions); }
                    catch (Exceptions.EverpointException) { continue; }
                    if (chord.GetPitchClasses().ToHashSet().SetEquals(target)) return chord;
                }
        return null;
    }

    /// <summary>No extensions, then one, then two.</summary>
    private static IReadOnlyList<ChordExtension[]> BuildExtensionSets()
    {
        var all = Enum.GetValues<ChordExtension>();
        var sets = new List<ChordExtension[]> { Array.Empty<ChordExtension>() };
        sets.AddRange(all.Select(e => new[] { e }));
        for (var i = 0; i < all.Length; i++)
            for (var j = i + 1; j < all.Length; j++)
                sets.Add([all[i], all[j]]);
        return sets;
    }
}
