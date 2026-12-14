using Avalonia.Controls;
using Everpoint.App.ViewModels;
using Everpoint.Core.Contracts;
using Everpoint.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Everpoint.App.Services;

/// <summary>The sound device, or none (no audio output, or muted): shared by the sound and metronome services.</summary>
public sealed class AudioDevice(AudioEngine? engine) : IDisposable
{
    public AudioEngine? Engine { get; } = engine;
    public void Dispose() => Engine?.Dispose();
}

/// <summary>
/// The dependency-injection container: every service, the view model and the main window are registered here once,
/// and each gets what it needs through its constructor instead of creating it itself.
/// </summary>
public static class Composition
{
    /// <param name="silent">No audio device (tests, screenshots).</param>
    public static ServiceProvider Build(bool silent = false)
    {
        var services = new ServiceCollection();

        // infrastructure
        services.AddSingleton(_ => new AudioDevice(silent ? null : AudioEngine.TryCreate()));
        services.AddSingleton<ISoundService>(sp => new SoundService(sp.GetRequiredService<AudioDevice>().Engine));
        services.AddSingleton<IMetronome>(sp => new MetronomeService(sp.GetRequiredService<AudioDevice>().Engine));
        services.AddSingleton(_ => new PreferencesStore(enabled: !silent)); // screenshots and tests leave the real settings alone
        services.AddSingleton<IElementRepository>(_ => new JsonElementRepository(JsonElementRepository.DefaultPath));

        // dialogs need the window that owns them, so the container hands out a factory
        services.AddSingleton<Func<Window, IDialogService>>(sp =>
            owner => new DialogService(new WindowDialogHost(owner), sp.GetRequiredService<IElementRepository>()));

        // view model and window
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
