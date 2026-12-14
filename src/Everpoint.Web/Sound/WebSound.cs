using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Sound;
using Microsoft.JSInterop;

namespace Everpoint.Web.Sound;

/// <summary>The same synthesis as the desktop app (Everpoint.Core), played in the browser through Web Audio.</summary>
public sealed class WebSound(IJSRuntime js)
{
    public Instrument Instrument { get; set; } = new SteelAcoustic();

    public async Task PlayAsync(Phrase phrase)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var renderer = new WaveRenderer(Environment.TickCount, Instrument);
        phrase.Play(renderer);
        var wav = renderer.ToWav();
        Console.WriteLine($"Rendered {phrase.Steps.Count} steps in {watch.ElapsedMilliseconds} ms");
        await js.InvokeAsync<double>("everAudio.play", wav);
    }

    public ValueTask StopAsync() => js.InvokeVoidAsync("everAudio.stop");
}
