using System.Globalization;
using System.Text.Json;
using Everpoint.Core.Export;
using Everpoint.Core.Model;
using Everpoint.Core.Storage;

// The pages are in English: titles and who wrote them in English whatever the machine's language.
CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
var names = Tuning.Standard.OpenStringsMidi.Select(m => NoteNames.ToName(m % 12)).ToList();
var pieces = FeaturedCatalogue.Pieces.Select(p => new
{
    key = p.Key,
    title = p.Title,
    by = p.By,
    kind = p.Kind.ToString().ToLowerInvariant(),
    tempo = p.Tempo,
    meter = p.Meter,
    bars = p.Phrase.BarCount,
    link = PhraseLink.Write(new Phrase(p.Phrase.Steps, p.Tempo, p.Phrase.BeatsPerBar, p.Phrase.Bars, p.Title), Tuning.Standard.OpenStringsMidi, p.Tone, int.MaxValue),
    tab = TextTab.Write(p.Phrase, names),
}).ToList();
var json = JsonSerializer.Serialize(pieces, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
File.WriteAllText(args[0], "// Written by tools/SiteData from the Featured catalogue: don't edit, run tools/publish_web.sh.\nexport default " + json + ";\n");
Console.WriteLine($"Featured for the site: {pieces.Count} pieces");
