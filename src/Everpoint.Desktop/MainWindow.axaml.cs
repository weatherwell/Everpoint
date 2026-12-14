using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Everpoint.App;

/// <summary>The desktop window around the app's view: its height, the dialogs as windows, restarting.</summary>
public partial class MainWindow : Window
{
    /// <summary>For the designer and screenshots: a window with its own silent services.</summary>
    public MainWindow() : this(Composition.Build(silent: true))
    {
    }

    private MainWindow(IServiceProvider services)
        : this(services.GetRequiredService<MainViewModel>(), services.GetRequiredService<Func<Window, IDialogService>>())
    {
    }

    /// <summary>Created by the DI container: the view model and a dialog factory come in through the constructor.</summary>
    public MainWindow(MainViewModel vm, Func<Window, IDialogService> dialogs)
    {
        InitializeComponent();
        View.Attach(vm, dialogs(this));
        DataContext = vm;
        vm.RestartRequested += (_, _) => Restart();

        _lowest = MinHeight;
        View.PageContent.SizeChanged += (_, _) => Dispatcher.UIThread.Post(FitHeight);
        Opened += (_, _) => FitHeight();
    }

    private readonly double _lowest;

    /// <summary>
    /// The window is never lower than what it shows (the neck keeps its size), as far as the screen allows;
    /// on a lower screen the page scrolls.
    /// </summary>
    private void FitHeight()
    {
        var body = View.PageContent;
        var needed = View.PageScroller.TranslatePoint(default, this)?.Y + body.Bounds.Height + body.Margin.Bottom;
        if (needed is not { } need || body.Bounds.Height <= 0) return;
        var titleBar = FrameSize is { } frame ? Math.Max(0, frame.Height - ClientSize.Height) : 0;
        var screen = Screens.ScreenFromWindow(this) is { } s ? s.WorkingArea.Height / s.Scaling - titleBar : double.PositiveInfinity;
        MinHeight = Math.Clamp(Math.Ceiling(need), _lowest, Math.Max(_lowest, screen));
        if (WindowState == WindowState.Normal && ClientSize.Height < MinHeight) Height = MinHeight;
    }

    /// <summary>Starts a fresh copy of the application (in the newly chosen language) and closes this one.</summary>
    private static void Restart()
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return;
        var args = Environment.GetCommandLineArgs().Skip(1).ToList();
        // started as "dotnet Everpoint.dll": the dll has to be passed again
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            args.Insert(0, Path.Combine(AppContext.BaseDirectory, "Everpoint.dll"));
        Logger.Info("Restarting to change the language");
        System.Diagnostics.Process.Start(exe, args);
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }
}
