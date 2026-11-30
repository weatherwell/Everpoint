using System.Diagnostics;
using Everpoint.Core.Contracts;
using Everpoint.Core.Services;

namespace Everpoint.App.Services;

/// <summary>
/// Plays any <see cref="IPlayable"/>: renders it to a WAV with <see cref="WaveRenderer"/>
/// and hands the file to the operating system's own player (no native audio libraries needed).
/// A new sound stops the previous one.
/// </summary>
public sealed class SoundService : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"everpoint-{Environment.ProcessId}.wav");
    private Process? _current;

    public void Play(IPlayable element)
    {
        var renderer = new WaveRenderer(seed: Environment.TickCount);
        element.Play(renderer);

        Stop();
        File.WriteAllBytes(_file, renderer.ToWav());
        _current = Process.Start(CreateStartInfo(_file))
                   ?? throw new InvalidOperationException("Audio player process did not start");
    }

    public void Stop()
    {
        try
        {
            if (_current is { HasExited: false }) _current.Kill();
        }
        catch (InvalidOperationException)
        {
            // already exited
        }
        _current?.Dispose();
        _current = null;
    }

    public void Dispose()
    {
        Stop();
        try { File.Delete(_file); } catch (IOException) { }
    }

    private static ProcessStartInfo CreateStartInfo(string file)
    {
        ProcessStartInfo info;
        if (OperatingSystem.IsMacOS())
            info = new ProcessStartInfo("afplay", [file]);
        else if (OperatingSystem.IsWindows())
            info = new ProcessStartInfo("powershell",
                ["-NoProfile", "-Command", $"(New-Object Media.SoundPlayer '{file}').PlaySync()"]);
        else
            info = new ProcessStartInfo("aplay", ["-q", file]);

        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        return info;
    }
}
