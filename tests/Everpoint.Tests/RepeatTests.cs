using System.Xml.Linq;
using Everpoint.Core.Import;

namespace Everpoint.Tests;

/// <summary>Repeat signs and alternate endings from Guitar Pro written out in playing order.</summary>
public class RepeatTests
{
    private static IReadOnlyList<int> Order(params string[] bars) =>
        GuitarProFile.PlayOrder([.. bars.Select(b => XElement.Parse($"<MasterBar>{b}</MasterBar>"))]);

    private const string Open = """<Repeat start="true" end="false" count="0" />""";
    private static string Close(int count = 2) => $"""<Repeat start="false" end="true" count="{count}" />""";
    private static string Ending(string n) => $"<AlternateEndings>{n}</AlternateEndings>";

    [Fact]
    public void No_repeats_plays_straight_through() =>
        Assert.Equal([0, 1, 2], Order("", "", ""));

    [Fact]
    public void Repeated_part_plays_twice() =>
        Assert.Equal([0, 1, 2, 1, 2, 3], Order("", Open, Close(), ""));

    [Fact]
    public void Repeat_count_is_how_many_times_it_plays() =>
        Assert.Equal([0, 0, 0, 0], Order("""<Repeat start="true" end="true" count="4" />"""));

    [Fact]
    public void Closing_repeat_without_an_opening_one_goes_back_to_the_start() =>
        Assert.Equal([0, 1, 0, 1, 2, 3, 2, 3], Order("", Close(), "", Close()));

    [Fact]
    public void First_and_second_endings_are_played_on_their_pass() =>
        // |: A B |1. C :|2. D | E
        Assert.Equal([0, 1, 2, 0, 1, 3, 4], Order(Open, "", Ending("1") + Close(), Ending("2"), ""));

    [Fact]
    public void An_ending_can_serve_several_passes() =>
        // |: A |1.2. B :|3. C   (played three times)
        Assert.Equal([0, 1, 0, 1, 0, 2], Order(Open, Ending("1 2") + Close(3), Ending("3")));

    [Fact]
    public void A_longer_ending_is_left_out_whole() =>
        // |: A |1.2. B | C :|3. D | E   (the number stands only over B)
        Assert.Equal([0, 1, 2, 0, 1, 2, 0, 3, 4], Order(Open, Ending("1 2"), Close(3), Ending("3"), ""));
}
