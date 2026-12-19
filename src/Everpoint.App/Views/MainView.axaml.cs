using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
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
        Page.ScrollChanged += (_, _) => KeepGuideRailInView();
        Controls.GlowDrift.Start(Backdrop, () => DataContext is MainViewModel { IsSoundPlaying: true });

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

        // a list showing its chosen item (a duration, a part of the song) scrolls itself; on a phone it must not
        // drag the whole page along to where it stands
        PageBody.AddHandler(RequestBringIntoViewEvent, (_, e) => { if (_compact) e.Handled = true; });

        Page.SizeChanged += (_, _) => AlignTop();
        NeckScroller.SizeChanged += (_, _) => AlignTop();

        // a phone (or a narrow window): one column, sections at the bottom, file actions in a menu
        SizeChanged += (_, e) => ApplyCompact(e.NewSize.Width < CompactWidth);
    }

    /// <summary>Below this width the page is laid out for a phone.</summary>
    private const double CompactWidth = 900;

    private bool _compact;

    /// <summary>
    /// The phone layout from the same parts: the info card on top, the neck right under it (with the
    /// playback panel and the tabs of a phrase), and only then the section's settings, to scroll down to; the three sections in a bar
    /// at the bottom; the rail's file actions in a "⋯" menu; the root notes in a row that scrolls sideways.
    /// </summary>
    /// <summary>
    /// The guide is one page: its text scrolls with everything else (one scroll bar), and on a wide window the topics
    /// stay in view beside it, as if pinned, down to the end of the text.
    /// </summary>
    private void KeepGuideRailInView()
    {
        if (_compact || !TechniqueGrid.IsVisible || GuideRail.TranslatePoint(new Avalonia.Point(0, 0), TechniqueGrid) is null)
        {
            GuideRail.RenderTransform = null;
            return;
        }
        var top = TechniqueGrid.TranslatePoint(new Avalonia.Point(0, 0), Page) is { } p ? p.Y : 0; // where the guide starts in the window
        var room = Math.Max(0, TechniqueGrid.Bounds.Height - GuideRail.Bounds.Height);
        var shift = Math.Clamp(12 - top, 0, room);
        GuideRail.RenderTransform = shift > 0 ? new Avalonia.Media.TranslateTransform(0, shift) : null;
    }

    private void ApplyCompact(bool compact)
    {
        if (compact == _compact) return;
        _compact = compact;

        // sections: header (middle) ⇄ bottom bar (full width)
        if (compact)
        {
            Header.Children.Remove(SectionSwitch);
            SectionSwitch.Width = double.NaN;
            SectionSwitch.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            BottomBar.Child = SectionSwitch;
        }
        else
        {
            BottomBar.Child = null;
            SectionSwitch.Width = 542;
            SectionSwitch.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            Header.Children.Insert(1, SectionSwitch);
        }
        BottomBar.IsVisible = compact;
        SectionList.Classes.Set("tight", compact);
        // header on a phone: file menu, view switch between, tone and settings (no room for the logo)
        HeaderLeft.IsVisible = !compact;
        HeaderRight.Children.Remove(ViewSwitches);
        Header.Children.Remove(ViewSwitches);
        if (compact) Header.Children.Insert(0, ViewSwitches);
        else HeaderRight.Children.Insert(1, ViewSwitches);
        Grid.SetColumn(ViewSwitches, compact ? 1 : 0); // between the file menu and the tone
        ViewSwitches.Classes.Set("tight", compact);
        HeaderRight.Spacing = compact ? 6 : 12;
        HeaderRight.Margin = new Avalonia.Thickness(compact ? 0 : 8, 0, 0, 0);
        ViewSwitches.HorizontalAlignment = compact ? Avalonia.Layout.HorizontalAlignment.Center : Avalonia.Layout.HorizontalAlignment.Stretch;
        FileMenuButton.IsVisible = compact;
        if (compact) WorkGrid.Children.Remove(Rail); // not just hidden: its binding would show it again
        else WorkGrid.Children.Insert(0, Rail);
        WorkGrid.ColumnDefinitions[0].Width = new GridLength(compact ? 0 : 160);

        // the guide: topics beside the text ⇄ above it
        TechniqueGrid.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "220,*");
        TechniqueGrid.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto" : "*");
        TechniqueGrid.Height = double.NaN; // as tall as its text: the page scrolls, not a window inside it
        KeepGuideRailInView();
        Grid.SetColumn(TopicPanel, compact ? 0 : 1);
        Grid.SetRow(TopicPanel, compact ? 1 : 0);
        TopicPanel.Padding = compact ? new Avalonia.Thickness(14, 10, 4, 10) : new Avalonia.Thickness(24, 14, 14, 14);

        // the info card, the neck, playback, the tabs, and the editor last, all full width
        EditorGrid.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "*,340");
        EditorGrid.MaxHeight = compact ? double.PositiveInfinity : 450;
        Grid.SetColumn(InfoFollow, compact ? 0 : 1);
        PageBody.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto,Auto,Auto,Auto,Auto" : "Auto,Auto,Auto");
        if (compact)
        {
            WorkGrid.Children.Remove(TransportRow);
            EditorGrid.Children.Remove(EditorPanel);
            PageBody.Children.Add(TransportRow);
            PageBody.Children.Add(EditorPanel);
        }
        else
        {
            PageBody.Children.Remove(TransportRow);
            PageBody.Children.Remove(EditorPanel);
            WorkGrid.Children.Add(TransportRow);
            EditorGrid.Children.Insert(0, EditorPanel);
        }
        ((Panel)Footer.Parent!).Children.Remove(Footer);
        (compact ? PageBody : Frame).Children.Add(Footer);
        Grid.SetRow(Footer, compact ? 5 : 3);
        Grid.SetRow(TransportRow, compact ? 2 : 1);
        Grid.SetRow(TabsRow, compact ? 3 : 2);
        // the video: beside the tabs ⇄ over the scrolling page, in sight with the neck and the tabs alike
        ((Panel)(compact ? TabsRow : PageDock)).Children.Remove(VideoCard);
        DockPanel.SetDock(VideoCard, Dock.Top);
        ((Panel)(compact ? PageDock : TabsRow)).Children.Insert(compact ? 0 : 1, VideoCard);
        VideoCard.Margin = compact ? new Avalonia.Thickness(0, 0, 0, 8) : new Avalonia.Thickness(8, 0, 0, 0);
        VideoPlace.FillsWidth = compact;
        VideoPlace.Window = compact ? PageDock : Page;
        FitTabsToVideo();
        Grid.SetRow(EditorPanel, compact ? 4 : 0);
        Transport.Margin = new Avalonia.Thickness(0, compact ? 0 : 8, 0, 0);
        EditorPanel.Margin = new Avalonia.Thickness(0, 0, compact ? 0 : 10, 0);
        InfoFollow.HasNeighbour = !compact; // in a column it takes its own height

        WideTransport.IsVisible = !compact;
        PhoneTransport.IsVisible = compact;
        Transport.Padding = compact ? new Avalonia.Thickness(14, 12) : new Avalonia.Thickness(16, 6);
        FitHeader();
        AlignTop();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Page.Offset = default; // from the top
            ShowRoot();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>The tabs are never lower than the smallest player allowed beside them.</summary>
    private void FitTabsToVideo() =>
        Tabs.MinHeight = !_compact && DataContext is MainViewModel { ShowsVideo: true } ? VideoView.Least + VideoCard.Padding.Top * 2 + 2 : 0;

    private void ShowVideo() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        VideoCard.BringIntoView(new Avalonia.Rect(VideoCard.Bounds.Size)), Avalonia.Threading.DispatcherPriority.Background); // once it has its size

    /// <summary>What the tallest section (the editor) needs besides the neck: its panels, playback and the tabs.</summary>
    private const double TallestWithoutNeck = 480;

    /// <summary>
    /// The panels start on the same line in every section: where the tallest one stands in the middle of the window.
    /// Only their lower edge, and the neck under it, moves.
    /// </summary>
    private void AlignTop()
    {
        var spare = Page.Bounds.Height - TallestWithoutNeck - NeckScroller.Bounds.Height;
        PageBody.Margin = new Avalonia.Thickness(14, _compact ? 0 : Math.Max(0, Math.Floor(spare / 2)), 14, _compact ? 14 : 2);
    }

    /// <summary>Where the twelve don't fit: scrolls the root notes so that the chosen one is in sight.</summary>
    private void ShowRoot()
    {
        if (DataContext is not MainViewModel vm || vm.Notes.Count == 0) return;
        var width = RootScroller.Extent.Width / vm.Notes.Count;
        var left = width * vm.Notes.ToList().FindIndex(n => n.PitchClass == vm.Root);
        var (from, view) = (RootScroller.Offset.X, RootScroller.Viewport.Width);
        if (left >= from && left + width <= from + view) return;
        RootScroller.Offset = new Avalonia.Vector(Math.Clamp(left + width / 2 - view / 2, 0, Math.Max(0, RootScroller.Extent.Width - view)), 0);
    }

    /// <summary>Shows the view model, with the dialogs of the platform (windows on the desktop, overlays in the browser).</summary>
    public void Attach(MainViewModel vm, IDialogService dialogs)
    {
        vm.AttachDialogs(dialogs);
        (VideoPlace.Player, VideoPlace.Dialogs) = (vm.Video, DialogLayer);
        ClipView.Dialogs = DialogLayer;
        VideoPlace.Window ??= Page;
        vm.BuildFrom(9, BuildMode.Scale, ScaleType.MinorPentatonic); // what Theory shows first: A minor pentatonic, box 1
        if (!vm.OpenShared(Site.Fragment)) vm.OpenStartPiece();
        DataContext = vm;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Root)) ShowRoot();
            if (e.PropertyName == nameof(MainViewModel.TopicText))
            {
                TopicScroller.Offset = default; // a new topic is read from its start
                if (Page.Offset.Y > 0 && TechniqueGrid.IsVisible) Page.Offset = default;
                Motion.FadeIn(TopicView);
            }
            if (e.PropertyName == nameof(MainViewModel.ShowsVideo))
            {
                FitTabsToVideo();
                if (vm.ShowsVideo) ShowVideo();
            }
            // a video plays only where it is seen
            if (e.PropertyName == nameof(MainViewModel.PhraseState) && vm is { ShowsVideo: true, PhraseState: MainViewModel.PlayState.Playing }) ShowVideo();
        };
        Board.FretMenuRequested += (_, e) => ShowBuildMenu(vm, e);
        _follower = new NeckFollower(NeckScroller, Board, () => vm.FollowNotes);
    }

    /// <summary>Where the site's own pages (terms, privacy, contact) are; the browser says which site it runs on.</summary>
    public static Uri Site { get; set; } = new("https://everpoint.me/");

    private void OnSitePage(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page })
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(Site, page)); // in a new tab: what is on the neck stays
    }

    /// <summary>The logo, its mark or its name: back to where the app starts.</summary>
    private void OnLogoTapped(object? sender, Avalonia.Input.TappedEventArgs e) =>
        (DataContext as MainViewModel)?.GoHomeCommand.Execute(null);

    /// <summary>The fingering menu closed: a place only tried out is not kept.</summary>
    private void OnFingeringClosed(object? sender, EventArgs e) =>
        (DataContext as MainViewModel)?.BackToWrittenPlaceCommand.Execute(null);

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

    /// <summary>From this width of the header even the longest tone's name leaves the sections in the middle.</summary>
    private const double ToneNameFrom = 1446;

    /// <summary>
    /// The root picker spans the whole header and sits in the exact middle of the window while the logo and the
    /// controls on the right leave it room; in a narrower window it moves into the middle column, between them.
    /// </summary>
    private void FitHeader()
    {
        // the tone by name where the sections stay in the middle all the same; else only its sign
        ToneName.IsVisible = ToneChevron.IsVisible = !_compact && Header.Bounds.Width >= ToneNameFrom;
        ToneButton.Classes.Set("small", !ToneName.IsVisible);
        if (SectionSwitch.Parent != Header) return; // at the bottom on a phone
        var side = Math.Max(HeaderLeft.Bounds.Width, HeaderRight.Bounds.Width) + 8;
        // between them it gives way rather than lie over the logo
        SectionSwitch.Width = Math.Clamp(Header.Bounds.Width - HeaderLeft.Bounds.Width - HeaderRight.Bounds.Width - 24, 400, 542);
        var symmetric = SectionSwitch.Width + 2 * side <= Header.Bounds.Width;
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
