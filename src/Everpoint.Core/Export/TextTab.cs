using System.Text;
using Everpoint.Core.Model;

namespace Everpoint.Core.Export;

/// <summary>
/// A phrase as plain-text tab, the kind pasted into forums and notes: six lines of dashes, thin string on top,
/// fret numbers where notes are struck, bars split by "|", a few bars per row.
/// </summary>
public static class TextTab
{
    /// <param name="stringNames">Open-string names from the lowest string up (E A D G B E).</param>
    public static string Write(Phrase phrase, IReadOnlyList<string> stringNames, string? title = null, int barsPerRow = 4)
    {
        var strings = stringNames.Count;
        var sb = new StringBuilder();
        if (title is not null) sb.AppendLine(title).AppendLine();
        sb.AppendLine($"{phrase.Tempo} BPM").AppendLine();

        // bars as columns of cells, one cell per step
        var bars = new List<List<string[]>>();
        var barStarts = phrase.BarStarts(phrase.Length);
        var starts = phrase.StepStarts();
        var bar = -1;
        for (var i = 0; i < phrase.Steps.Count; i++)
        {
            var index = 0;
            while (index + 1 < barStarts.Count && starts[i] >= barStarts[index + 1] - 1e-9) index++;
            while (bar < index) { bars.Add([]); bar++; }
            var step = phrase.Steps[i];
            var cell = new string[strings];
            foreach (var note in step.Notes)
                if (!step.Tied && note.StringIndex < strings)
                    cell[note.StringIndex] = note.Style?.Dead == true ? "x"
                        : note.Style switch { { SlideFrom: < 0 } => "/", { SlideFrom: > 0 } => "\\", _ => PhraseStep.LegatoMark(note, i > 0 ? phrase.Steps[i - 1] : null) ?? "" } // up the neck, down
                          + FretOf(note) + (note.Technique is { MaxBend: > 0 } ? "b" : "")
                          + note.Style?.SlideOut switch { < 0 => "\\", > 0 => "/", _ => "" };
            bars[^1].Add(cell);
        }

        var width = stringNames.Max(n => n.Length);
        for (var row = 0; row < bars.Count; row += barsPerRow)
        {
            var lines = Enumerable.Range(0, strings).Select(s => new StringBuilder(stringNames[s].PadRight(width) + "|")).ToArray();
            foreach (var cells in bars.Skip(row).Take(barsPerRow))
            {
                foreach (var cell in cells)
                {
                    var w = cell.Max(c => c?.Length ?? 1) + 1;
                    for (var s = 0; s < strings; s++) lines[s].Append("-").Append((cell[s] ?? "").PadRight(w - 1, '-'));
                }
                foreach (var line in lines) line.Append("-|");
            }
            for (var s = strings - 1; s >= 0; s--) sb.AppendLine(lines[s].ToString()); // thin string on top
            sb.AppendLine();
        }
        return sb.ToString();
    }

    /// <summary>The fret, in the brackets tabs put round harmonics: a natural one, or one made with the picking hand.</summary>
    private static string FretOf(VoicingNote note) =>
        note.Style is not { IsHarmonic: true } style ? $"{note.Fret}"
        : style.Harmonic == HarmonicKind.Natural ? $"<{note.Fret}>" : $"[{note.Fret}]";
}
