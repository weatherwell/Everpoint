using Avalonia;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Everpoint.App.Controls;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Model;
using Everpoint.Core.Services;
using Everpoint.Core.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Everpoint.App;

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
        vm.AttachDialogs(dialogs(this));
        vm.BuildFrom(9, BuildMode.Scale, Core.Model.ScaleType.MinorPentatonic); // start: A minor pentatonic, box 1
        DataContext = vm;

        // Real neck picture with measured frets; without it a dark neck is drawn with the same number of frets.
        if (AssetLoader.Exists(NeckArtwork.Image))
        {
            Board.NeckImage = new Bitmap(AssetLoader.Open(NeckArtwork.Image));
            Board.Geometry = NeckArtwork.Geometry;
            Board.VerticalStretch = NeckArtwork.VerticalStretch;
        }
        else
        {
            Board.Geometry = NeckGeometry.Procedural(vm.Board.FretCount);
        }

        Board.FretMenuRequested += (_, e) => ShowBuildMenu(vm, e);
        vm.RestartRequested += (_, _) => Restart();
        // Root picker exactly in the middle when the sides fit, otherwise between them (nothing cut off)
        Header.SizeChanged += (_, _) => FitHeader();
        HeaderRight.SizeChanged += (_, _) => FitHeader(); // other switches in another mode
        Opened += (_, _) => FitHeader();

        _lowest = MinHeight;
        PageBody.SizeChanged += (_, _) => Dispatcher.UIThread.Post(FitHeight);
        Opened += (_, _) => FitHeight();
    }

    private readonly double _lowest;

    /// <summary>
    /// The window is never lower than what it shows (the neck keeps its size), as far as the screen allows;
    /// on a lower screen the page scrolls.
    /// </summary>
    private void FitHeight()
    {
        var needed = Page.TranslatePoint(default, this)?.Y + PageBody.Bounds.Height + PageBody.Margin.Bottom;
        if (needed is not { } need || PageBody.Bounds.Height <= 0) return;
        var titleBar = FrameSize is { } frame ? Math.Max(0, frame.Height - ClientSize.Height) : 0;
        var screen = Screens.ScreenFromWindow(this) is { } s ? s.WorkingArea.Height / s.Scaling - titleBar : double.PositiveInfinity;
        MinHeight = Math.Clamp(Math.Ceiling(need), _lowest, Math.Max(_lowest, screen));
        if (WindowState == WindowState.Normal && ClientSize.Height < MinHeight) Height = MinHeight;
    }

    /// <summary>
    /// The root picker spans the whole header and sits in the exact middle of the window while the logo and the
    /// controls on the right leave it room; in a narrower window it moves into the middle column, between them.
    /// </summary>
    private void FitHeader()
    {
        var side = Math.Max(HeaderLeft.Bounds.Width, HeaderRight.Bounds.Width) + 8;
        var symmetric = RootPicker.Bounds.Width + 2 * side <= Header.Bounds.Width;
        Grid.SetColumn(RootPicker, symmetric ? 0 : 1);
        Grid.SetColumnSpan(RootPicker, symmetric ? 3 : 1);
    }

    /// <summary>Starts a fresh copy of the application (in the newly chosen language) and closes this one.</summary>
    private static void Restart()
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return;
        var args = Environment.GetCommandLineArgs().Skip(1).ToList();
        // started as "dotnet Everpoint.App.dll": the dll has to be passed again
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            args.Insert(0, Path.Combine(AppContext.BaseDirectory, "Everpoint.App.dll"));
        Logger.Info("Restarting to change the language");
        System.Diagnostics.Process.Start(exe, args);
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    /// <summary>Right-click menu on the neck: build an interval, chord or scale from the clicked note.</summary>
    private void ShowBuildMenu(MainViewModel vm, FretMenuRequestedEventArgs e)
    {
        var pitchClass = vm.Board.GetNoteAt(e.StringIndex, e.Fret);
        var note = Core.Model.NoteNames.ToName(pitchClass);

        MenuItem Item(Choice choice, BuildMode mode)
        {
            var item = new MenuItem { Header = choice.Label };
            ToolTip.SetTip(item, choice.Hint);
            item.Click += (_, _) => vm.BuildFrom(pitchClass, mode, choice.Value);
            return item;
        }

        MenuItem Group(string header, IEnumerable<Choice> choices, BuildMode mode) =>
            new() { Header = header, ItemsSource = choices.Select(c => Item(c, mode)).ToList() };

        var justNote = new MenuItem { Header = Localization.Strings.Menu_JustNote };
        justNote.Click += (_, _) => vm.BuildFrom(pitchClass, BuildMode.Note);

        var menu = new ContextMenu
        {
            ItemsSource = new Control[]
            {
                new MenuItem { Header = string.Format(Localization.Strings.Menu_From, note), IsEnabled = false },
                new Separator(),
                justNote,
                Group(Localization.Strings.Menu_Interval, vm.IntervalSizes, BuildMode.Interval),
                Group(Localization.Strings.Menu_Chord, vm.ChordQualities, BuildMode.Chord),
                new MenuItem
                {
                    // scales: one submenu per family (Major modes, Pentatonic & blues …)
                    Header = Localization.Strings.Menu_Scale,
                    ItemsSource = vm.ScaleFamilies.Select(f => Group(f.Label,
                        vm.ScaleTypes.Where(c => ((Core.Model.ScaleType)c.Value).Family() == (Core.Model.ScaleFamily)f.Value),
                        BuildMode.Scale)).ToList(),
                },
            },
        };
        menu.Open(Board);
    }
}
