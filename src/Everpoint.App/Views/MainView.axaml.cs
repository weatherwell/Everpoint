using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Everpoint.App.Controls;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;
using Everpoint.Core.Model;

namespace Everpoint.App.Views;

/// <summary>
/// The whole app on one page: header, rail, editor, info, neck and tab strip. The desktop shows it in a window,
/// the browser on its own.
/// </summary>
public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();

        // Real neck picture with measured frets; without it a dark neck is drawn with the same number of frets.
        if (AssetLoader.Exists(NeckArtwork.Image))
        {
            Board.NeckImage = new Bitmap(AssetLoader.Open(NeckArtwork.Image));
            Board.Geometry = NeckArtwork.Geometry;
            Board.VerticalStretch = NeckArtwork.VerticalStretch;
        }
        else
        {
            Board.Geometry = NeckGeometry.Procedural(24); // the view model's neck has 24 frets
        }

        // Root picker exactly in the middle when the sides fit, otherwise between them (nothing cut off)
        Header.SizeChanged += (_, _) => FitHeader();
        HeaderRight.SizeChanged += (_, _) => FitHeader(); // other switches in another mode
        AttachedToVisualTree += (_, _) => FitHeader();
    }

    /// <summary>Shows the view model, with the dialogs of the platform (windows on the desktop, overlays in the browser).</summary>
    public void Attach(MainViewModel vm, IDialogService dialogs)
    {
        vm.AttachDialogs(dialogs);
        vm.BuildFrom(9, BuildMode.Scale, ScaleType.MinorPentatonic); // start: A minor pentatonic, box 1
        DataContext = vm;
        Board.FretMenuRequested += (_, e) => ShowBuildMenu(vm, e);
        _follower = new NeckFollower(NeckScroller, Board, () => vm.FollowNotes);
    }

    /// <summary>The settings menu always opens at its top (focusing a control inside would scroll it a little).</summary>
    private void OnSettingsOpened(object? sender, EventArgs e)
    {
        if (!_settingsGuarded)
        {
            // a control that takes focus as the menu opens asks to be scrolled into view: not while it opens
            SettingsBody.AddHandler(RequestBringIntoViewEvent, (_, args) =>
            {
                if (_settingsOpening) args.Handled = true;
            });
            _settingsGuarded = true;
        }
        _settingsOpening = true;
        SettingsScroller.Offset = default;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            SettingsScroller.Offset = default;
            _settingsOpening = false;
        }, TimeSpan.FromMilliseconds(400));
    }

    private bool _settingsGuarded, _settingsOpening;
    private NeckFollower? _follower;

    /// <summary>Dialogs as cards over this view (the browser has no windows).</summary>
    public IDialogHost Overlays => _overlays ??= new OverlayDialogHost(DialogLayer, this, () => SettingsButton.Flyout?.Hide());
    private IDialogHost? _overlays;

    /// <summary>The scrolling page under the header, and what it holds (the desktop window fits its height to it).</summary>
    public ScrollViewer PageScroller => Page;
    public Control PageContent => PageBody;

    /// <summary>
    /// The root picker spans the whole header and sits in the exact middle of the window while the logo and the
    /// controls on the right leave it room; in a narrower window it moves into the middle column, between them.
    /// </summary>
    private void FitHeader()
    {
        var side = Math.Max(HeaderLeft.Bounds.Width, HeaderRight.Bounds.Width) + 8;
        var symmetric = SectionSwitch.Bounds.Width + 2 * side <= Header.Bounds.Width;
        Grid.SetColumn(SectionSwitch, symmetric ? 0 : 1);
        Grid.SetColumnSpan(SectionSwitch, symmetric ? 3 : 1);
    }

    /// <summary>Right-click menu on the neck: build an interval, chord or scale from the clicked note.</summary>
    private void ShowBuildMenu(MainViewModel vm, FretMenuRequestedEventArgs e)
    {
        var pitchClass = vm.Board.GetNoteAt(e.StringIndex, e.Fret);
        var note = NoteNames.ToName(pitchClass);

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
                        vm.ScaleTypes.Where(c => ((ScaleType)c.Value).Family() == (ScaleFamily)f.Value),
                        BuildMode.Scale)).ToList(),
                },
            },
        };
        menu.Open(Board);
    }
}
