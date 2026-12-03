using Everpoint.App;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Contracts;
using Everpoint.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Everpoint.Tests;

/// <summary>The DI container: everything the app needs is registered and resolvable.</summary>
public class CompositionTests
{
    [Fact]
    public void Container_builds_and_resolves_the_services_and_the_view_model()
    {
        using var services = Composition.Build(silent: true); // ValidateOnBuild: a missing registration fails here
        Assert.IsType<SoundService>(services.GetRequiredService<ISoundService>());
        Assert.IsType<JsonElementRepository>(services.GetRequiredService<IElementRepository>());
        Assert.NotNull(services.GetRequiredService<MetronomeService>());
        Assert.Null(services.GetRequiredService<AudioDevice>().Engine); // silent: no audio device opened
        Assert.NotNull(services.GetService<Func<Avalonia.Controls.Window, IDialogService>>());
    }

    [Fact]
    public void Services_are_singletons_shared_by_everyone()
    {
        using var services = Composition.Build(silent: true);
        Assert.Same(services.GetRequiredService<MainViewModel>(), services.GetRequiredService<MainViewModel>());
        Assert.Same(services.GetRequiredService<ISoundService>(), services.GetRequiredService<ISoundService>());
    }

    [Fact]
    public void The_main_window_is_registered()
    {
        using var services = Composition.Build(silent: true);
        Assert.True(services.GetRequiredService<IServiceProviderIsService>().IsService(typeof(MainWindow)));
    }
}
