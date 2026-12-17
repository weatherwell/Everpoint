using Avalonia.Controls;
using Avalonia.Interactivity;
using Everpoint.App.Controls;
using Everpoint.App.Localization;
using Everpoint.App.Services;
using Everpoint.App.ViewModels;

namespace Everpoint.App.Views;

/// <summary>A complaint about a published piece. For copyright it asks for all that a takedown notice must have.</summary>
public partial class ReportPanel : DialogPanel
{
    private readonly Community? _community;
    private readonly CommunityTrack? _track;

    public ReportPanel() => InitializeComponent();

    public ReportPanel(Community community, CommunityTrack track) : this()
    {
        (_community, _track) = (community, track);
        DialogTitle = Strings.Community_Report;
        EnterMovesOn(Email, FullName, Contact, Work);
        About.Text = $"{track.Title} · {track.Composer}";
        Choice[] reasons = [new("copyright", Strings.Report_Copyright, ""), new("spam", Strings.Report_Spam, ""), new("other", Strings.Report_Other, "")];
        Reasons.ItemsSource = reasons;
        Reasons.SelectedIndex = 0;
    }

    private string Reason => (Reasons.SelectedItem as Choice)?.Value as string ?? "copyright";

    private void OnReason(object? sender, SelectionChangedEventArgs e) =>
        Notice.IsVisible = Statements.IsVisible = Note.IsVisible = Reason == "copyright";

    private void Say(string? text) => (Wrong.Text, Wrong.IsVisible) = (text, text is not null);

    private async void OnSend(object? sender, RoutedEventArgs e)
    {
        if (_community is null || _track is null) return;
        bool Empty(TextBox box) => string.IsNullOrWhiteSpace(box.Text);
        var copyright = Reason == "copyright";
        if (!(Email.Text ?? "").Contains('@') || (copyright ? Empty(FullName) || Empty(Contact) || Empty(Work) || Statements.IsChecked != true : Empty(Details)))
        {
            Say(copyright ? Strings.Report_Incomplete : Strings.Community_Invalid);
            return;
        }
        Say(null);
        Send.IsEnabled = false;
        try
        {
            var held = await _community.ReportAsync(_track.Id, new CommunityReport(Reason, Email.Text ?? "", Details.Text ?? "",
                FullName.Text ?? "", Contact.Text ?? "", Work.Text ?? "", Statements.IsChecked == true));
            About.Text = held ? Strings.Report_Held : Strings.Report_Sent;
            foreach (var part in ((Panel)About.Parent!).Children) part.IsVisible = part == About;
            Send.IsVisible = false;
            CloseButton.Content = Strings.Button_Close;
        }
        catch (CommunityException ex) { Say(ex.Message); }
        finally { Send.IsEnabled = true; }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
