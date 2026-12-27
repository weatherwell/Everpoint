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
        Controls.ColorTheme.Prepare(this);
        LayoutUpdated += (_, _) => SweepThemeSoon();
        PageBody.LayoutUpdated += (_, _) => AlignPinnedRail();
        // a click anywhere else lets go of the typed tempo (and takes it)
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox { Classes: var c } box && c.Contains("tempo")
                && !(e.Source is Avalonia.Visual v && Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(box, v)))
            {
                Focusable = true;
                Focus();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Controls.GlowDrift.Start(Backdrop, () => DataContext is MainViewModel { IsSoundPlaying: true });
        WireSectionDrag();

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
        // after the layout, not in it: finding the switch's own width lays it out again
        Header.SizeChanged += (_, _) => CenterSwitchesSoon();
        Page.SizeChanged += (_, _) => FitSheetSoon();
        PageBody.SizeChanged += (_, _) => FitSheetSoon();
        ViewSwitches.SizeChanged += (_, _) => CenterSwitchesSoon();
        ViewSwitches.LayoutUpdated += (_, _) => { if (_compact && Math.Abs(ViewSwitches.DesiredSize.Width - _switchesWidth) > 0.5) CenterSwitchesSoon(); };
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
    /// <summary>The pinned topics start level with the guide's text, as they would in the page itself.</summary>
    private void AlignPinnedRail()
    {
        if (_compact || !TechniqueGrid.IsVisible || TechniqueGrid.TranslatePoint(new Avalonia.Point(0, Page.Offset.Y), Page) is not { } at) return;
        if (Math.Abs(PinnedRail.Margin.Top - at.Y) > 0.5) PinnedRail.Margin = new Avalonia.Thickness(0, at.Y, 0, 0);
    }

    /// <summary>
    /// On a phone the view switch stands in the middle of the screen, not of the room between the buttons (they are
    /// wider on the right); a switch too wide for that moves aside only as far as it has to.
    /// </summary>
    private bool _centering;
    private double _switchesWidth = -1;

    private void CenterSwitchesSoon()
    {
        if (_centering) return;
        _centering = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { _centering = false; CenterSwitches(); }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void CenterSwitches()
    {
        if (!_compact || ViewSwitches.Parent != Header) return;
        var width = Header.Bounds.Width;
        var from = FileMenuButton.Bounds.Right;
        var to = HeaderRight.Bounds.Left;
        if (width <= 0 || to <= from) return;
        if (DataContext is MainViewModel { ShowsShapeSwitch: true })
        {
            // the theory's switch is as wide as the room between the buttons: it takes all of it
            (ViewSwitches.Margin, ViewSwitches.MaxWidth, ViewSwitches.HorizontalAlignment) = (new Avalonia.Thickness(from, 0, width - to, 0), double.PositiveInfinity, Avalonia.Layout.HorizontalAlignment.Center);
            _switchesWidth = ViewSwitches.DesiredSize.Width;
            return;
        }
        var own = ViewSwitches.Bounds.Width;
        var left = Math.Clamp((width - own) / 2, from, Math.Max(from, to - own));
        (ViewSwitches.Margin, ViewSwitches.MaxWidth, ViewSwitches.HorizontalAlignment) = (new Avalonia.Thickness(left, 0, 0, 0), to - left, Avalonia.Layout.HorizontalAlignment.Left);
        _switchesWidth = ViewSwitches.DesiredSize.Width;
    }

    /// <summary>
    /// Play on a wide window: the sheet on top, the neck under it, the playback bar last; no file rail (its actions are
    /// in the menu over the sheet). The editor's own order everywhere else.
    /// </summary>
    /// <summary>
    /// Play on a low window: the sheet gives up rows (whole ones) until the neck and the playback bar fit under it.
    /// Measured after the layout, from what is left over or missing.
    /// </summary>
    private void FitSheet()
    {
        // a wide window, Play and the editor: the tabs' panel takes all the height left, so the page itself never
        // scrolls and nothing is left empty under it; the rows scroll inside the panel
        if (DataContext is not MainViewModel { IsPhraseMode: true, IsCovered: false } || _compact)
        {
            if (!double.IsPositiveInfinity(Sheet.MaxSheetHeight)) Sheet.MaxSheetHeight = double.PositiveInfinity;
            return;
        }
        var spare = Page.Viewport.Height - Page.Extent.Height - 4; // all the page's content, its margins included
        if (Page.Viewport.Height <= 0 || SheetScroll.Bounds.Height <= 0) return;
        var wanted = Math.Max(MinSheet, Math.Floor(SheetScroll.Bounds.Height + spare));
        if (Math.Abs(wanted - Sheet.MaxSheetHeight) > 1) Sheet.MaxSheetHeight = wanted;
    }

    private const double MinSheet = 150; // a window too low for even this: the page scrolls

    private bool _fitting;

    private void FitSheetSoon()
    {
        if (_fitting) return;
        _fitting = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => { _fitting = false; FitSheet(); }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void ApplyPlayLayout()
    {
        var play = DataContext is MainViewModel { IsPlayView: true };
        WorkGrid.ColumnDefinitions[0].Width = new GridLength(_compact || play ? 0 : 160);
        AlignTop();
        FitSheetSoon();
        // a phone: the files are in the header's menu already; the title on a line of its own over the tempo and tuning
        SheetMenu.IsVisible = !_compact;
        PlayLine.Children.Remove(PlayTitle);
        DockPanel.SetDock(PlayTitle, _compact ? Dock.Top : Dock.Left);
        PlayTitle.Margin = new Avalonia.Thickness(_compact ? 4 : 0, 0, 0, _compact ? 4 : 0);
        if (_compact) PlayLine.Children.Insert(0, PlayTitle); else PlayLine.Children.Add(PlayTitle);
        ((Panel)PlayTuning.Parent!).Children.Remove(PlayTuning); // the tuning beside the title there
        if (_compact) PlayTitle.Children.Insert(0, PlayTuning); else PlayLine.Children.Insert(1, PlayTuning);
        if (_compact)
        {
            // the sheet first, then the neck, the playback bar; in the editor its own order
            Grid.SetRow(TabsRow, play ? 0 : 3);
            Grid.SetRow(NeckRow, 1);
            Grid.SetRow(WorkGrid, play ? 3 : 0);
            return;
        }
        // Play: the sheet, the playback bar right under it (the video comes out of it as a tab), the neck last
        Grid.SetRow(TabsRow, play ? 0 : 2);
        Grid.SetRow(NeckRow, play ? 2 : 1);
        Grid.SetRow(WorkGrid, play ? 1 : 0);
        Grid.SetColumnSpan(TransportRow, 2);
        TransportRow.Margin = new Avalonia.Thickness(0, play ? -8 : 0, 0, 0); // under the sheet, as close as under the editor
    }

    private void ApplyCompact(bool compact)
    {
        if (compact == _compact) return;
        _compact = compact;
        AccountPlace.IsVisible = !compact; // on a phone the account is in the ••• menu
        VolumeButton.IsVisible = !compact; // and the phone's own buttons set the volume: room for the switch in the middle
        MixList.Width = compact ? 300 : 400; // the tracks' menu fits a phone's width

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
            SectionSwitch.Width = 780;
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
        Grid.SetColumn(ViewSwitches, 0); // over the whole header, placed by CenterSwitches
        Grid.SetColumnSpan(ViewSwitches, compact ? 3 : 1);
        ViewSwitches.Margin = default;
        ViewSwitches.MaxWidth = double.PositiveInfinity;
        ViewSwitches.Classes.Set("tight", compact);
        HeaderRight.Spacing = compact ? 6 : 12;
        HeaderRight.Margin = new Avalonia.Thickness(compact ? 0 : 8, 0, 0, 0);
        ViewSwitches.HorizontalAlignment = compact ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Stretch;
        FileMenuButton.IsVisible = compact;
        if (compact) WorkGrid.Children.Remove(Rail); // not just hidden: its binding would show it again
        else WorkGrid.Children.Insert(0, Rail);

        // the view switches in the header only on a phone; on a wide window they sit where they act (the playback bar, the theory panel)
        ViewSwitches.IsVisible = compact;
        ShapeRow.IsVisible = !compact;

        // the guide: topics beside the text ⇄ above it
        TechniqueGrid.ColumnDefinitions = new ColumnDefinitions(compact ? "*" : "220,*");
        TechniqueGrid.RowDefinitions = new RowDefinitions(compact ? "Auto,Auto" : "*");
        TechniqueGrid.Height = double.NaN; // as tall as its text: the page scrolls, not a window inside it
        // the topics: pinned beside the scrolling page on a wide window, above the text on a phone
        ((Panel)GuideRail.Parent!).Children.Remove(GuideRail);
        if (compact) TechniqueGrid.Children.Insert(0, GuideRail);
        else PinnedRail.Children.Add(GuideRail);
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
        ApplyPlayLayout(); // Play puts the sheet first
        // the video: beside the tabs ⇄ over the scrolling page, in sight with the neck and the tabs alike
        PlaceVideo();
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

    /// <summary>
    /// Where the song's video stands: over the scrolling page on a phone; in Play beside the neck, so the sheet keeps
    /// the window's width (beside the sheet when the neck is put away); in the editor beside the tabs.
    /// </summary>
    private void PlaceVideo()
    {
        if (_staged) { PlaceVideoOnStage(); return; }
        var play = !_compact && DataContext is MainViewModel { IsPlayView: true };
        Panel target = _compact ? PageDock : play ? PageBody : TabsRow;
        if (VideoCard.Parent != target)
        {
            ((Panel?)VideoCard.Parent)?.Children.Remove(VideoCard);
            DockPanel.SetDock(VideoCard, Dock.Top);
            if (target == PageBody) target.Children.Add(VideoCard); // over the sheet
            else target.Children.Insert(_compact ? 0 : Math.Min(1, target.Children.Count), VideoCard);
        }
        // Play: a tab that comes up out of the playback bar at its right end, over the corner of the sheet, as small as
        // YouTube allows (200 high); it can't be closed, only the video removed. The editor: beside the tabs.
        Grid.SetColumn(VideoCard, play ? 0 : 1);
        Grid.SetRow(VideoCard, 0);
        // small on a wide window in both sections (the editor's sheet wraps its bars beside it); a phone's fills the width
        VideoCard.Height = _compact ? double.NaN : VideoView.Least + VideoCard.Padding.Top * 2 + 2;
        VideoCard.VerticalAlignment = play ? Avalonia.Layout.VerticalAlignment.Bottom
            : _compact ? Avalonia.Layout.VerticalAlignment.Stretch : Avalonia.Layout.VerticalAlignment.Top;
        VideoCard.HorizontalAlignment = play ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Stretch;
        VideoCard.CornerRadius = new Avalonia.CornerRadius(16);
        VideoSide.IsVisible = _compact; // on a wide window its settings are in the playback bar's menu (the two notes)
        // over the sheet: solid, so no notes show through it
        if (play) VideoCard.Background = new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#1D1B2C"));
        else VideoCard.ClearValue(Border.BackgroundProperty);
        VideoCard.Margin = _compact ? new Avalonia.Thickness(0, 0, 0, 8)
            : play ? new Avalonia.Thickness(0) // its lower right corner on the sheet panel's
            : new Avalonia.Thickness(8, 0, 0, 0);
        VideoPlace.FillsWidth = _compact;
        VideoPlace.Window = _compact ? PageDock : Page;
        FitTabsToVideo();
    }

    /// <summary>The row beside the player is never lower than the smallest player allowed (YouTube's least is 200 high).</summary>
    private void FitTabsToVideo()
    {
        var least = !_compact && DataContext is MainViewModel { ShowsVideo: true } ? VideoView.Least + VideoCard.Padding.Top * 2 + 2 : 0;
        Tabs.MinHeight = VideoCard.Parent == PageBody ? Math.Max(0, least - 8) : least; // in Play the tab stands over the sheet: no lower than it
    }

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
        // Play and the editor are the exception: they start right under the header, all the height left is for the tabs
        var play = DataContext is MainViewModel { IsPhraseMode: true, IsCovered: false };
        var spare = play ? 0 : Page.Bounds.Height - TallestWithoutNeck - NeckScroller.Bounds.Height;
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
        // an address of a section or topic opens it; the address follows what is opened from then on
        if (Route is var (path, _, replace))
        {
            if (Site.Fragment.Length <= 1) vm.Navigate(path);
            _route = path == "/" && vm.Route == "/editor" ? "/" : vm.Route;
            replace(_route, vm.RouteTitle);
        }
        DataContext = vm;
        _ = vm.StartAccountAsync();
        Avalonia.Threading.DispatcherTimer.RunOnce(WarmSettings, TimeSpan.FromSeconds(2.5));
        ApplyPlayLayout();
        if (vm.SelectedTheme.Value is not Controls.ColorTheme.Classic) Avalonia.Threading.Dispatcher.UIThread.Post(ApplyTheme);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.ShowsShapeSwitch)) CenterSwitchesSoon();
            if (e.PropertyName == nameof(MainViewModel.IsPlayView)) ApplyPlayLayout();
            if (e.PropertyName is nameof(MainViewModel.ModeIndex) or nameof(MainViewModel.IsCovered)) { AlignTop(); FitSheetSoon(); }
            if (e.PropertyName is nameof(MainViewModel.IsPlayView) or nameof(MainViewModel.IsNeckHidden)) PlaceVideo();
            if (e.PropertyName == nameof(MainViewModel.IsPlayView) && !vm.IsPlayView) vm.IsStage = false; // the stage is Play's
            if (e.PropertyName == nameof(MainViewModel.IsStage)) ApplyStage(vm.IsStage);
            if (e.PropertyName == nameof(MainViewModel.SelectedTheme)) ApplyTheme();
            if (e.PropertyName is nameof(MainViewModel.SelectedFeaturedMode) or nameof(MainViewModel.TopicText) or nameof(MainViewModel.ModeIndex)
                && !_navigating && !_routePending && Route is var (_, push, _))
            {
                // once the switch has settled: on its way it passes through other sections
                _routePending = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    _routePending = false;
                    if (_navigating || vm.Route == _route || (_route == "/" && vm.Route == "/editor")) return;
                    _route = vm.Route;
                    push(_route, vm.RouteTitle);
                });
            }
            if (e.PropertyName == nameof(MainViewModel.IsCovered))
                Page.VerticalScrollBarVisibility = vm.IsCovered ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;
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

    /// <summary>In the browser: the page's path when it opened, and how to write a new address (pushed or replacing).</summary>
    public static (string Path, Action<string, string> Push, Action<string, string> Replace)? Route { get; set; }
    private string _route = "/";
    private bool _navigating, _routePending;

    /// <summary>Back or Forward in the browser: opens what the address names.</summary>
    public void ShowRoute(string path)
    {
        if (DataContext is not MainViewModel vm) return;
        _navigating = true;
        try { vm.Navigate(path); }
        finally { _navigating = false; }
        _route = path == "/" && vm.Route == "/editor" ? "/" : vm.Route;
        Route?.Replace(_route, vm.RouteTitle);
    }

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
    /// <summary>The settings menu: all of it at once where the window is tall enough, else as tall as the window, scrolling in itself only.</summary>
    private void FitSettings() => SettingsScroller.MaxHeight = Math.Max(240, Math.Min(860, Bounds.Height - 96));

    private void OnSettingsOpened(object? sender, EventArgs e)
    {
        FitSettings();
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

    /// <summary>A click on the tempo selects it: the new number is typed over it.</summary>
    private void OnTempoFocus(object? sender, Avalonia.Input.FocusChangedEventArgs e)
    {
        if (sender is TextBox box) Avalonia.Threading.Dispatcher.UIThread.Post(box.SelectAll);
    }

    /// <summary>The field let go: a number outside 40–220 (or none) gives way to the tempo as it is.</summary>
    private void OnTempoLeft(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is TextBox box && DataContext is MainViewModel vm)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Text = vm.TempoField);
    }

    /// <summary>Enter takes the typed tempo, Escape puts the shown one back: either way the field lets go.</summary>
    private void OnTempoKey(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (sender is not TextBox box || e.Key is not (Avalonia.Input.Key.Enter or Avalonia.Input.Key.Escape)) return;
        if (e.Key == Avalonia.Input.Key.Escape && DataContext is MainViewModel vm) box.Text = vm.TempoField;
        Focusable = true; // the field lets go: the view itself takes the keys again
        Focus();
        e.Handled = true;
    }

    /// <summary>The shift field let go: whatever it took or refused, it shows the shift as it is now.</summary>
    private void OnShiftLeft(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is TextBox box && DataContext is MainViewModel vm)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => box.Text = vm.VideoShiftField);
    }

    /// <summary>Enter takes the typed shift, Escape puts the shown one back.</summary>
    private void OnShiftKey(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (sender is not TextBox box || e.Key is not (Avalonia.Input.Key.Enter or Avalonia.Input.Key.Escape)) return;
        if (e.Key == Avalonia.Input.Key.Escape && DataContext is MainViewModel vm) box.Text = vm.VideoShiftField;
        Focusable = true;
        Focus();
        e.Handled = true;
    }

    /// <summary>
    /// The settings menu is built once, unseen, soon after the start: its first opening then costs no more than any other.
    /// </summary>
    private void WarmSettings()
    {
        if (SettingsButton.Flyout is not Flyout flyout || _settingsGuarded) return;
        FitSettings();
        flyout.FlyoutPresenterClasses.Add("warming");
        flyout.ShowAt(SettingsButton);
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            flyout.Hide();
            flyout.FlyoutPresenterClasses.Remove("warming");
        }, TimeSpan.FromMilliseconds(60));
    }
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
        SectionSwitch.Width = Math.Clamp(Header.Bounds.Width - HeaderLeft.Bounds.Width - HeaderRight.Bounds.Width - 24, 440, 780);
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

    // ---- Create: the sections dragged into another order (the intro and the outro stay where they are) ----

    private CreateSectionViewModel? _dragged;
    private Point _dragStart;
    private bool _isDragging;

    private void WireSectionDrag()
    {
        CreateSectionList.AddHandler(PointerPressedEvent, OnSectionPressed, Avalonia.Interactivity.RoutingStrategies.Bubble);
        CreateSectionList.AddHandler(PointerMovedEvent, OnSectionMoved, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        CreateSectionList.AddHandler(PointerReleasedEvent, (_, _) => EndSectionDrag(), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        CreateSectionList.AddHandler(PointerCaptureLostEvent, (_, _) => EndSectionDrag(), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private IEnumerable<Border> SectionCards() =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(CreateSectionList).OfType<Border>().Where(b => b.Classes.Contains("sectioncard"));

    private void OnSectionPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(CreateSectionList).Properties.IsLeftButtonPressed || e.Source is not Visual source) return;
        // the card's own buttons and texture list work as usual
        for (Visual? v = source; v is not null && v != CreateSectionList; v = Avalonia.VisualTree.VisualExtensions.GetVisualParent(v))
        {
            if (v is Button or ComboBox) return;
            if (v is Border { DataContext: CreateSectionViewModel { IsMovable: true } item } b && b.Classes.Contains("sectioncard"))
            {
                _dragged = item;
                _dragStart = e.GetPosition(CreateSectionList);
                e.Pointer.Capture(CreateSectionList);
                e.Handled = true;
                return;
            }
        }
    }

    private void OnSectionMoved(object? sender, Avalonia.Input.PointerEventArgs e)
    {
        if (_dragged is null || DataContext is not MainViewModel vm) return;
        var at = e.GetPosition(CreateSectionList);
        if (!_isDragging)
        {
            if (Math.Abs(at.X - _dragStart.X) + Math.Abs(at.Y - _dragStart.Y) < 6) return;
            _isDragging = true;
        }
        foreach (var card in SectionCards())
        {
            card.Classes.Set("dragged", ReferenceEquals(card.DataContext, _dragged));
            if (card.TranslatePoint(new Point(0, 0), CreateSectionList) is not { } topLeft) continue;
            if (!new Rect(topLeft, card.Bounds.Size).Contains(at) || card.DataContext is not CreateSectionViewModel over) continue;
            var from = vm.CreateSections.IndexOf(_dragged);
            var to = vm.CreateSections.IndexOf(over);
            if (from != to) vm.MoveCreateSection(from, to);
            break;
        }
    }

    private void EndSectionDrag()
    {
        if (_dragged is null) return;
        _dragged = null;
        _isDragging = false;
        foreach (var card in SectionCards()) card.Classes.Set("dragged", false);
    }

    // ---- the stage: the neck and the video alone on a quiet screen, to record the song ----

    private bool _staged;
    private Avalonia.Threading.DispatcherTimer? _stageIdle;

    // where the video and the logo stand on the stage, kept while the page is open: their middles as parts of the
    // stage's width and height (null = the first time: placed by the layout), the video's height, the logo's size
    private static Avalonia.Point? _videoAt, _brandAt;
    private static double _videoHeight, _brandScale = 1;
    // the vertical frame (9:16, for phones) and the neck's angle, kept while the page is open
    private static bool _stageVertical;
    private static double _neckAngle;

    /// <summary>What a press on the stage is dragging: the video, its size, the logo, its size; or nothing.</summary>
    private enum StageDrag { None, Video, VideoSize, Brand, BrandSize, NeckStart, NeckEnd }
    private StageDrag _drag;
    private Avalonia.Point _dragFrom;
    private (Avalonia.Point At, double Size) _stageDragStart;

    /// <summary>
    /// Onto the stage: the page (header, sheet, panels) is hidden and dimmed, the neck goes edge to edge and the song's
    /// video floats over it. Back: they return to where they were and the page lays itself out again.
    /// </summary>
    private void ApplyStage(bool on)
    {
        if (on == _staged) return;
        _staged = on;
        ((Panel)NeckScroller.Parent!).Children.Remove(NeckScroller);
        Board.IsBare = on;
        Board.IsHitTestVisible = !on; // a tap anywhere plays or pauses, the neck too
        Board.Margin = new Avalonia.Thickness(0, on ? 0 : 2);
        // not in the picture; it still follows the notes
        NeckScroller.HorizontalScrollBarVisibility = on ? Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        Backdrop.Opacity = on ? 0.92 : 1; // the gradient stays, quieter
        Board.MinFretWidth = on ? 0 : 30; // the whole neck in the width, even on a phone
        if (on)
        {
            StageNeck.Children.Add(NeckScroller);
            PlaceVideoOnStage();
            Frame.IsVisible = false;
            Stage.IsVisible = true;
            StageGlow.Classes.Add("breathing");
            Stage.LayoutUpdated += OnStageLaidOut;
            Stage.PointerCaptureLost += OnStageCaptureLost;
            StageVertical.IsChecked = _stageVertical;
            StageAngle.Value = _neckAngle;
            Stage.Focus(); // Space and Esc keep working with the page hidden
            ShowStageHandles();
            FullScreen?.Invoke(true);
            Avalonia.Threading.Dispatcher.UIThread.Post(LayoutStage, Avalonia.Threading.DispatcherPriority.Background);
        }
        else
        {
            Stage.LayoutUpdated -= OnStageLaidOut;
            Stage.PointerCaptureLost -= OnStageCaptureLost;
            StageNeck.RenderTransform = null;
            StageFrame.RenderTransform = null;
            NeckRow.Children.Insert(0, NeckScroller);
            StageCanvas.Children.Remove(VideoCard);
            VideoCard.ClearValue(WidthProperty);
            VideoCard.Padding = new Avalonia.Thickness(6);
            VideoCard.Classes.Add("glass");
            VideoPlace.Player?.Round(0);
            StageGlow.Classes.Remove("breathing");
            Stage.IsVisible = false;
            Stage.Cursor = Avalonia.Input.Cursor.Default;
            _stageIdle?.Stop();
            _drag = StageDrag.None;
            Frame.IsVisible = true;
            PlaceVideo();
            AlignTop();
            FitSheetSoon();
            Focusable = true;
            Focus();
            FullScreen?.Invoke(false);
        }
    }

    /// <summary>After each layout: the logo and the neck have their sizes only then (placing the same again changes nothing).</summary>
    private void OnStageLaidOut(object? sender, EventArgs e) => LayoutStage();

    private static void Put(Control control, double left, double top)
    {
        if (Math.Abs(Canvas.GetLeft(control) - left) > 0.5 || double.IsNaN(Canvas.GetLeft(control))) Canvas.SetLeft(control, left);
        if (Math.Abs(Canvas.GetTop(control) - top) > 0.5 || double.IsNaN(Canvas.GetTop(control))) Canvas.SetTop(control, top);
    }

    /// <summary>The video on the stage: its picture fills the rounded window (the corners of the picture are cut off).</summary>
    private void PlaceVideoOnStage()
    {
        if (VideoCard.Parent != StageCanvas)
        {
            ((Panel?)VideoCard.Parent)?.Children.Remove(VideoCard);
            StageCanvas.Children.Insert(0, VideoCard);
        }
        VideoCard.Classes.Remove("glass");
        VideoCard.Padding = default;
        VideoCard.Margin = default;
        VideoCard.ClearValue(Border.BackgroundProperty);
        VideoCard.CornerRadius = new Avalonia.CornerRadius(StageCorner);
        VideoCard.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        VideoCard.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        VideoSide.IsVisible = false;
        VideoPlace.FillsWidth = false;
        VideoPlace.Window = Stage;
        VideoPlace.Player?.Round(StageCorner * StageScale);
        LayoutStage();
    }

    private const double StageCorner = 16;
    private const double Wide = 16.0 / 9;

    /// <summary>The video no smaller than YouTube allows (the size it has on the page), no larger than the stage.</summary>
    private double VideoHeightLimit(double height) =>
        Math.Clamp(height, VideoView.Least, Math.Max(VideoView.Least, Math.Min(Stage.Bounds.Width * 0.96 / Wide, Stage.Bounds.Height * 0.9)));

    /// <summary>
    /// Puts the video, the logo and their handles where they were left, or, the first time: the logo at the top in
    /// the middle, the video right above the neck.
    /// </summary>
    private void LayoutStage()
    {
        if (!_staged || Stage.Bounds.Width < 10) return;
        var (w, h, oy, hv) = StageBox();

        // the frame: the whole picture, or in the vertical frame the same picture shrunk to its width, the frame then
        // as tall as the screen: what was the picture sits in its middle, the video and the logo can go anywhere in it
        var scale = StageScale;
        var spare = -(hv - h) / 2;
        var frameMargin = new Avalonia.Thickness(0, spare, 0, spare);
        if (StageFrame.Margin != frameMargin) StageFrame.Margin = frameMargin;
        if (StageFrame.RenderTransform is not Avalonia.Media.ScaleTransform { ScaleX: var fs } || Math.Abs(fs - scale) > 0.0001)
        {
            StageFrame.RenderTransformOrigin = new Avalonia.RelativePoint(0.5, 0.5, Avalonia.RelativeUnit.Relative);
            StageFrame.RenderTransform = new Avalonia.Media.ScaleTransform(scale, scale);
            VideoPlace.Player?.Round(StageCorner * scale);
        }
        StageCrop.IsVisible = _stageVertical;
        if (_stageVertical && (Math.Abs(StageCrop.Width - h * 9 / 16) > 0.5 || double.IsNaN(StageCrop.Width)))
            (StageCrop.Width, StageCrop.Height) = (Math.Round(h * 9 / 16), h);

        // the logo
        var brandScale = Math.Min(_brandScale, BrandScaleMost(w));
        StageBrand.RenderTransformOrigin = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative);
        if (StageBrand.RenderTransform is not Avalonia.Media.ScaleTransform { ScaleX: var sx } || Math.Abs(sx - brandScale) > 0.001)
            StageBrand.RenderTransform = new Avalonia.Media.ScaleTransform(brandScale, brandScale);
        var brand = StageBrand.DesiredSize * brandScale;
        var brandAt = _brandAt ?? new Avalonia.Point(0.5, (brand.Height / 2 + (_compact ? 14 : 24)) / h);
        var bx = Math.Clamp(brandAt.X * w - brand.Width / 2, 0, Math.Max(0, w - brand.Width));
        var by = Math.Clamp(oy + brandAt.Y * h - brand.Height / 2, 0, Math.Max(0, hv - brand.Height));
        Put(StageBrand, bx, by);
        Put(BrandSizer, bx + brand.Width - 14, by + brand.Height - 14);

        // the video
        var shows = DataContext is MainViewModel { ShowsVideo: true };
        VideoGrip.IsVisible = VideoSizer.IsVisible = shows;
        // with a video the neck goes a little lower, the video gets the room above it
        var top = shows ? Math.Round(h * 0.26) : 0;
        var neckTop = PlaceNeck(w, hv, oy + top + (h - top) / 2);
        if (!shows) return;
        // the first time: between the logo and the neck, as large as the room there allows (360 high at most)
        var gap = _compact ? 16 : 28;
        var vh = VideoHeightLimit(_videoHeight > 0 ? _videoHeight : Math.Min(_compact ? w / Wide : 360, neckTop - by - brand.Height - 2 * gap));
        var vw = Math.Round(vh * Wide);
        var videoAt = _videoAt ?? new Avalonia.Point(0.5, (Math.Max(by + brand.Height + gap + vh / 2, neckTop - gap - vh / 2) - oy) / h);
        var vx = Math.Clamp(videoAt.X * w - vw / 2, 0, Math.Max(0, w - vw));
        var vy = Math.Clamp(oy + videoAt.Y * h - vh / 2, 0, Math.Max(0, hv - vh));
        if (Math.Abs(VideoCard.Width - vw) > 0.5 || double.IsNaN(VideoCard.Width)) VideoCard.Width = vw;
        if (Math.Abs(VideoCard.Height - vh) > 0.5 || double.IsNaN(VideoCard.Height)) VideoCard.Height = vh;
        Put(VideoCard, vx, vy);
        // the grip above the video's middle (below it when there is no room above), the size handle off its lower right corner
        Put(VideoGrip, vx + vw / 2 - VideoGrip.Width / 2, vy >= 26 ? vy - 24 : vy + vh + 6);
        Put(VideoSizer, Math.Min(w - VideoSizer.Width, vx + vw + 2), Math.Min(hv - VideoSizer.Height, vy + vh + 2));
    }

    /// <summary>
    /// The picture in its own units: its width and the height of what fills the screen when wide (w, h), where that
    /// sits in the frame (oy) and the frame's whole height (hv): taller in the vertical frame, the same otherwise.
    /// </summary>
    private (double W, double H, double Oy, double Hv) StageBox()
    {
        var (w, h) = (Stage.Bounds.Width, Stage.Bounds.Height);
        var hv = h / StageScale;
        return (w, h, (hv - h) / 2, hv);
    }

    /// <summary>The logo as large as the width allows in the vertical frame (it is shrunk there); otherwise a little over its own size.</summary>
    private double BrandScaleMost(double w) =>
        _stageVertical && StageBrand.DesiredSize.Width > 0 ? Math.Max(1.2, w * 0.96 / StageBrand.DesiredSize.Width) : 1.2;

    /// <summary>How much the picture is shrunk: in the vertical frame, to fit 9:16 of the screen's height.</summary>
    private double StageScale => _stageVertical && Stage.Bounds.Width > 0 ? Math.Min(1, Stage.Bounds.Height * 9 / 16 / Stage.Bounds.Width) : 1;

    // how far each end of the neck was pushed out of the picture by hand (along the neck), to show only the frets in use, larger
    private static double _neckOutStart, _neckOutEnd;

    /// <summary>
    /// The neck across the picture at its angle, turned about the point (w/2, cy): as long as it takes for its ends to
    /// stay past the picture's edges (the first and the last fret a little cut off when turned), and longer by what
    /// its ends were pushed out by hand. Its handles go where it leaves the picture. Returns the neck's top.
    /// </summary>
    private double PlaceNeck(double w, double h, double cy)
    {
        var thick = StageNeck.Bounds.Height;
        var angle = _neckAngle % 360;
        var cx = w / 2;
        var rad = angle * Math.PI / 180;
        var (ux, uy) = (Math.Cos(rad), Math.Sin(rad));
        var (nx, ny) = (-uy, ux);
        double Exit(double px, double py, double dx, double dy)
        {
            var t = double.MaxValue;
            if (dx > 1e-9) t = Math.Min(t, (w - px) / dx); else if (dx < -1e-9) t = Math.Min(t, -px / dx);
            if (dy > 1e-9) t = Math.Min(t, (h - py) / dy); else if (dy < -1e-9) t = Math.Min(t, -py / dy);
            return Math.Max(0, t);
        }
        var half = w / 2;
        if (angle % 180 != 0 && thick > 0)
        {
            half = 0;
            foreach (var o in new[] { -thick / 2, thick / 2 })
            foreach (var s in new[] { -1, 1 })
                half = Math.Max(half, Exit(cx + o * nx, cy + o * ny, s * ux, s * uy));
            half = Math.Round(half * 1.03); // a little past: the end frets are eaten, the ends never show
        }
        var (start, end) = (_neckOutStart, _neckOutEnd);
        var length = 2 * half + start + end;
        var neckTop = cy - thick / 2;
        var margin = new Avalonia.Thickness(cx - half - start, neckTop, w - (cx + half + end), 0);
        if (StageNeck.Margin != margin) StageNeck.Margin = margin;
        // turned about the picture's point, not the neck's own middle: pushing one end out keeps the rest in place
        var origin = new Avalonia.RelativePoint(length > 0 ? (half + start) / length : 0.5, 0.5, Avalonia.RelativeUnit.Relative);
        if (StageNeck.RenderTransformOrigin != origin) StageNeck.RenderTransformOrigin = origin;
        if (StageNeck.RenderTransform is Avalonia.Media.RotateTransform { Angle: var a } ? Math.Abs(a - angle) > 0.01 : angle != 0)
            StageNeck.RenderTransform = angle == 0 ? null : new Avalonia.Media.RotateTransform(angle);
        // the handles: where the neck's middle line leaves the picture, a little inside
        var (back, ahead) = (Exit(cx, cy, -ux, -uy), Exit(cx, cy, ux, uy));
        PutRound(NeckStart, cx - ux * back, cy - uy * back, w, h);
        PutRound(NeckEnd, cx + ux * ahead, cy + uy * ahead, w, h);
        _neckAxis = (ux, uy);
        return neckTop;
    }

    private (double X, double Y) _neckAxis = (1, 0);

    /// <summary>A round handle with its middle at a point, kept inside the picture.</summary>
    private static void PutRound(Control handle, double x, double y, double w, double h)
    {
        var r = handle.Width / 2;
        Put(handle, Math.Clamp(x, r + 4, w - r - 4) - r, Math.Clamp(y, r + 4, h - r - 4) - r);
    }

    private void OnStageVertical(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        _stageVertical = StageVertical.IsChecked == true;
        LayoutStage();
        Stage.Focus(); // Space still plays
    }

    private void OnStageAngle(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        _neckAngle = e.NewValue;
        StageAngleText.Text = $"{e.NewValue:0}°";
        LayoutStage();
    }

    /// <summary>In the browser: the page fills the screen (true) or stops (false). Null on the desktop.</summary>
    public static Action<bool>? FullScreen { get; set; }

    /// <summary>The browser left full screen by itself (its own Esc): off the stage too.</summary>
    public void FullScreenChanged(bool on)
    {
        if (!on && DataContext is MainViewModel { IsStage: true } vm) vm.IsStage = false;
    }

    private static bool Within(Visual? v, Visual of) => v is not null && (v == of || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(of, v));

    /// <summary>
    /// A press on a handle or the logo starts dragging it; on the way out or the video it is theirs; anywhere else it
    /// plays or pauses.
    /// </summary>
    private void OnStagePressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        ShowStageHandles();
        if (Within(e.Source as Visual, StageLeave) || Within(e.Source as Visual, StageTools)) return;
        // by where the press is, not by what took it: a faded handle is still there to be taken
        var p = e.GetPosition(StageCanvas);
        var brandScale = Math.Min(_brandScale, BrandScaleMost(StageBox().W));
        var size = StageBrand.DesiredSize * brandScale;
        var brand = new Rect(Canvas.GetLeft(StageBrand), Canvas.GetTop(StageBrand), size.Width, size.Height);
        var video = new Rect(Canvas.GetLeft(VideoCard), Canvas.GetTop(VideoCard), VideoCard.Bounds.Width, VideoCard.Bounds.Height);
        bool On(Control handle) => handle.IsVisible
            && new Rect(Canvas.GetLeft(handle), Canvas.GetTop(handle), handle.Bounds.Width, handle.Bounds.Height).Inflate(8).Contains(p);
        (_drag, _stageDragStart) = p switch
        {
            _ when On(VideoGrip) => (StageDrag.Video, (video.Center, 0.0)),
            _ when On(VideoSizer) => (StageDrag.VideoSize, (video.Center, video.Height)),
            _ when On(BrandSizer) => (StageDrag.BrandSize, (brand.Center, brandScale)),
            _ when On(NeckStart) => (StageDrag.NeckStart, (default(Avalonia.Point), _neckOutStart)),
            _ when On(NeckEnd) => (StageDrag.NeckEnd, (default(Avalonia.Point), _neckOutEnd)),
            _ when brand.Contains(p) => (StageDrag.Brand, (brand.Center, 0.0)),
            _ => (StageDrag.None, default),
        };
        if (_drag == StageDrag.None && VideoCard.IsVisible && video.Contains(p)) return; // YouTube's own
        e.Handled = true;
        if (_drag == StageDrag.None)
        {
            (DataContext as MainViewModel)?.PlayCommand.Execute(null);
            return;
        }
        _dragFrom = e.GetPosition(StageFrame); // in the picture's own size, also when it is shrunk
        e.Pointer.Capture(Stage);
    }

    private void OnStageMoved(object? sender, Avalonia.Input.PointerEventArgs e)
    {
        ShowStageHandles();
        if (_drag == StageDrag.None) return;
        var (w, h, oy, _) = StageBox();
        var d = e.GetPosition(StageFrame) - _dragFrom;
        var along = d.X * _neckAxis.X + d.Y * _neckAxis.Y;
        var (at, size) = _stageDragStart;
        switch (_drag)
        {
            case StageDrag.Video:
                _videoAt = new Avalonia.Point((at.X + d.X) / w, (at.Y + d.Y - oy) / h);
                break;
            case StageDrag.Brand:
                _brandAt = new Avalonia.Point((at.X + d.X) / w, (at.Y + d.Y - oy) / h);
                break;
            // an end dragged inwards pushes that end further out: the frets left in the picture grow
            case StageDrag.NeckStart:
                _neckOutStart = Math.Clamp(size + along * 2, 0, w * 3);
                break;
            case StageDrag.NeckEnd:
                _neckOutEnd = Math.Clamp(size - along * 2, 0, w * 3);
                break;
            case StageDrag.VideoSize:
            {
                // the upper left corner stays: the middle moves by half the growth
                var grown = VideoHeightLimit(size + Math.Max(d.Y, d.X / Wide)) - size;
                _videoHeight = size + grown;
                _videoAt = new Avalonia.Point((at.X + grown * Wide / 2) / w, (at.Y + grown / 2 - oy) / h);
                break;
            }
            case StageDrag.BrandSize:
            {
                var natural = StageBrand.DesiredSize;
                var scale = Math.Clamp(size + d.X / Math.Max(1, natural.Width), 0.4, BrandScaleMost(w));
                var grown = natural * (scale - size);
                _brandScale = scale;
                _brandAt = new Avalonia.Point((at.X + grown.Width / 2) / w, (at.Y + grown.Height / 2 - oy) / h);
                break;
            }
        }
        LayoutStage();
    }

    /// <summary>The page lost the pointer (it left the window, the window lost focus): the drag ends where it is.</summary>
    private void OnStageCaptureLost(object? sender, Avalonia.Input.PointerCaptureLostEventArgs e) => _drag = StageDrag.None;

    private void OnStageReleased(object? sender, Avalonia.Input.PointerReleasedEventArgs e)
    {
        if (_drag == StageDrag.None) return;
        _drag = StageDrag.None;
        e.Pointer.Capture(null);
    }

    /// <summary>The way out, the handles and the pointer show while it moves, and go after a moment of stillness: out of the picture.</summary>
    private void ShowStageHandles()
    {
        SetHandles(1);
        Stage.Cursor = Avalonia.Input.Cursor.Default;
        _stageIdle ??= new Avalonia.Threading.DispatcherTimer(TimeSpan.FromSeconds(2.5), Avalonia.Threading.DispatcherPriority.Normal, (_, _) =>
        {
            _stageIdle!.Stop();
            if (!_staged || _drag != StageDrag.None) return;
            SetHandles(0);
            Stage.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.None);
        });
        _stageIdle.Stop();
        _stageIdle.Start();
    }

    private void SetHandles(double opacity)
    {
        foreach (var handle in new Control[] { StageLeave, StageTools, StageCrop, VideoGrip, VideoSizer, BrandSizer, NeckStart, NeckEnd }) handle.Opacity = opacity;
    }

    // ---- the colour theme ----

    private void ApplyTheme()
    {
        if (DataContext is not MainViewModel vm) return;
        Controls.ColorTheme.Apply((string)vm.SelectedTheme.Value, [(Visual?)TopLevel.GetTopLevel(this) ?? this]);
    }

    private bool _sweepPending;

    /// <summary>
    /// What appeared since (a menu opened, a list filled in) recoloured too, at most a few times a second: their
    /// fixed colours come from templates made after the theme was applied.
    /// </summary>
    private void SweepThemeSoon()
    {
        if (_sweepPending || Controls.ColorTheme.Current == Controls.ColorTheme.Classic) return;
        _sweepPending = true;
        Avalonia.Threading.DispatcherTimer.RunOnce(() =>
        {
            _sweepPending = false;
            Controls.ColorTheme.Sweep((Visual?)TopLevel.GetTopLevel(this) ?? this);
        }, TimeSpan.FromMilliseconds(250));
    }
}
