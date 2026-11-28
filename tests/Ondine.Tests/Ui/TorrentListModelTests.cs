using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

public class TorrentListModelTests {
    private static IEnumerable<string> Ids(TorrentListModel model) => model.Rows.Select(static row => row.Id);

    [Fact]
    public void AnEmptySnapshot_GivesNoRowsAndNoFocus() {
        var model = new TorrentListModel();

        var selection = model.Update([]);

        model.Rows.Should().BeEmpty();
        model.TotalCount.Should().Be(0);
        selection.Should().BeEquivalentTo(ListSelection.None);
    }

    [Fact]
    public void Rows_AreInTheOrderTheTorrentsWereAdded() {
        var model = new TorrentListModel();

        model.Update(Torrents.Many("c", "a", "b"));

        Ids(model).Should().Equal("c", "a", "b");
    }

    [Fact]
    public void TheFocus_SurvivesChangingValues() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a", "b", "c"));
        model.Remember(1, [1]);

        var selection = model.Update([
            Torrents.Make("a", progress: 0.9),
            Torrents.Make("b", progress: 0.1, downloadRate: 5000),
            Torrents.Make("c", TorrentStatus.Seeding, isComplete: true),
        ]);

        selection.Focused.Should().Be(1);
        selection.Selected.Should().Equal(1);
        model.Rows[1].DownloadRate.Should().Be(5000);
    }

    [Fact]
    public void AChangingValue_NeverMovesARowByItself() {
        var model = new TorrentListModel(ColumnId.Size, SortDirection.Ascending);
        model.Update([Torrents.Make("small", size: 10), Torrents.Make("big", size: 1000)]);
        model.Sort(ColumnId.Size, SortDirection.Ascending);
        model.Remember(0, [0]);

        var selection = model.Update([Torrents.Make("small", size: 5000), Torrents.Make("big", size: 1000)]);

        Ids(model).Should().Equal("small", "big");
        selection.Focused.Should().Be(0);
    }

    [Fact]
    public void Sort_OrdersByTheColumn_BothWays_KeepingTheFocusedTorrent() {
        var model = new TorrentListModel();
        model.Update([
            Torrents.Make("medium", size: 500),
            Torrents.Make("big", size: 1000),
            Torrents.Make("small", size: 10),
        ]);
        model.Remember(2, [2]);

        var ascending = model.Sort(ColumnId.Size, SortDirection.Ascending);

        Ids(model).Should().Equal("small", "medium", "big");
        ascending.Focused.Should().Be(0, "the focus stays on the small torrent");
        ascending.Selected.Should().Equal(0);
        model.SortBy.Should().Be(ColumnId.Size);

        var descending = model.Sort(ColumnId.Size, SortDirection.Descending);

        Ids(model).Should().Equal("big", "medium", "small");
        descending.Focused.Should().Be(2);
        model.Direction.Should().Be(SortDirection.Descending);
    }

    [Fact]
    public void Sort_KeepsTheAddedOrderBetweenEqualValues_EitherWay() {
        var model = new TorrentListModel();
        model.Update([
            Torrents.Make("first", size: 10),
            Torrents.Make("second", size: 10),
            Torrents.Make("third", size: 20),
        ]);

        model.Sort(ColumnId.Size, SortDirection.Descending);

        Ids(model).Should().Equal("third", "first", "second");
    }

    [Fact]
    public void Sort_ByNothing_PutsTheAddedOrderBack_AndDescendingReversesIt() {
        var model = new TorrentListModel();
        model.Update([
            Torrents.Make("b", name: "Beta"),
            Torrents.Make("a", name: "Alpha"),
            Torrents.Make("c", name: "Gamma"),
        ]);
        model.Sort(ColumnId.Name, SortDirection.Ascending);
        Ids(model).Should().Equal("a", "b", "c");

        model.Sort(null, SortDirection.Ascending);
        Ids(model).Should().Equal("b", "a", "c");

        model.Sort(null, SortDirection.Descending);
        Ids(model).Should().Equal("c", "a", "b");
    }

    [Fact]
    public void Sort_ByTimeLeft_PutsUnknownLast() {
        var model = new TorrentListModel();
        model.Update([
            Torrents.Make("unknown", timeLeft: null),
            Torrents.Make("long", timeLeft: TimeSpan.FromHours(2)),
            Torrents.Make("short", timeLeft: TimeSpan.FromMinutes(1)),
        ]);

        model.Sort(ColumnId.TimeLeft, SortDirection.Ascending);

        Ids(model).Should().Equal("short", "long", "unknown");
    }

    [Fact]
    public void NewTorrents_GoAtTheEnd_UntilTheNextSort() {
        var model = new TorrentListModel();
        model.Update([Torrents.Make("b", size: 20), Torrents.Make("c", size: 30)]);
        model.Sort(ColumnId.Size, SortDirection.Ascending);

        model.Update([Torrents.Make("b", size: 20), Torrents.Make("c", size: 30), Torrents.Make("a", size: 1)]);
        Ids(model).Should().Equal("b", "c", "a");

        model.Sort(ColumnId.Size, SortDirection.Ascending);
        Ids(model).Should().Equal("a", "b", "c");
    }

    [Fact]
    public void RemovingTheFocusedTorrent_MovesTheFocusToTheNextRow_AndSelectsIt() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a", "b", "c"));
        model.Remember(1, [1]);

        var selection = model.Update(Torrents.Many("a", "c"));

        selection.Focused.Should().Be(1, "c came after b");
        model.Rows[selection.Focused].Id.Should().Be("c");
        selection.Selected.Should().Equal(1);
    }

    [Fact]
    public void RemovingTheLastRow_WhileFocused_MovesTheFocusToThePreviousOne() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a", "b", "c"));
        model.Remember(2, [2]);

        var selection = model.Update(Torrents.Many("a", "b"));

        selection.Focused.Should().Be(1);
        model.Rows[1].Id.Should().Be("b");
    }

    [Fact]
    public void RemovingEveryTorrent_LeavesNoFocus() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a"));
        model.Remember(0, [0]);

        var selection = model.Update([]);

        selection.Should().BeEquivalentTo(ListSelection.None);
        model.FocusedId.Should().BeNull();
    }

    [Fact]
    public void RemovingAnotherTorrent_KeepsTheFocusOnTheSameTorrent_AtItsNewIndex() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a", "b", "c"));
        model.Remember(2, [0, 2]);

        var selection = model.Update(Torrents.Many("b", "c"));

        selection.Focused.Should().Be(1);
        selection.Selected.Should().Equal(1);
        model.Rows[1].Id.Should().Be("c");
    }

    [Fact]
    public void RemovingTheFocusedTorrent_KeepsTheRestOfTheSelection() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a", "b", "c"));
        model.Remember(1, [0, 1]);

        var selection = model.Update(Torrents.Many("a", "c"));

        selection.Focused.Should().Be(1);
        selection.Selected.Should().Equal(0);
    }

    [Theory]
    [InlineData(nameof(ListFilter.All), new[] {
        "fetching", "checking", "queued", "downloading", "queued-done", "seeding",
        "paused", "metered", "blocked", "error" })]
    [InlineData(nameof(ListFilter.Downloading), new[] { "fetching", "checking", "queued", "downloading" })]
    [InlineData(nameof(ListFilter.Seeding), new[] { "queued-done", "seeding" })]
    [InlineData(nameof(ListFilter.Paused), new[] { "paused", "metered", "blocked" })]
    [InlineData(nameof(ListFilter.WithErrors), new[] { "error" })]
    public void EachFilter_ShowsItsTorrents(string filter, string[] expected) {
        var model = new TorrentListModel(filter: Enum.Parse<ListFilter>(filter));

        model.Update([
            Torrents.Make("fetching", TorrentStatus.FetchingDetails),
            Torrents.Make("checking", TorrentStatus.Checking),
            Torrents.Make("queued", TorrentStatus.Queued),
            Torrents.Make("downloading", TorrentStatus.Downloading),
            Torrents.Make("queued-done", TorrentStatus.Queued, isComplete: true),
            Torrents.Make("seeding", TorrentStatus.Seeding, isComplete: true),
            Torrents.Make("paused", TorrentStatus.Paused),
            Torrents.Make("metered", TorrentStatus.PausedMetered),
            Torrents.Make("blocked", TorrentStatus.BlockedByVpn),
            Torrents.Make("error", TorrentStatus.Error),
        ]);

        Ids(model).Should().Equal(expected);
        model.TotalCount.Should().Be(10);
        model.All.Should().HaveCount(10);
    }

    [Fact]
    public void SetFilter_KeepsTheFocusOnATorrentItStillShows() {
        var model = new TorrentListModel();
        model.Update([
            Torrents.Make("a", TorrentStatus.Paused),
            Torrents.Make("b", TorrentStatus.Seeding, isComplete: true),
            Torrents.Make("c", TorrentStatus.Seeding, isComplete: true),
        ]);
        model.Remember(2, [2]);

        var selection = model.SetFilter(ListFilter.Seeding);

        model.Filter.Should().Be(ListFilter.Seeding);
        Ids(model).Should().Equal("b", "c");
        selection.Focused.Should().Be(1);
    }

    [Fact]
    public void ATorrentLeavingTheFilterWhileFocused_PassesTheFocusOn() {
        var model = new TorrentListModel(filter: ListFilter.Downloading);
        model.Update(Torrents.Many("a", "b", "c"));
        model.Remember(1, [1]);

        // b finishes, so the Downloading filter no longer shows it.
        var selection = model.Update([
            Torrents.Make("a"),
            Torrents.Make("b", TorrentStatus.Seeding, isComplete: true),
            Torrents.Make("c"),
        ]);

        Ids(model).Should().Equal("a", "c");
        model.Rows[selection.Focused].Id.Should().Be("c");
        selection.Selected.Should().Equal(selection.Focused);
    }

    [Fact]
    public void FocusTorrent_FocusesAndSelectsItsRow_OrChangesNothingWhenNotShown() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a", "b"));
        model.Remember(0, [0]);

        model.FocusTorrent("b").Should().BeEquivalentTo(new ListSelection(1, [1]));
        model.FocusedId.Should().Be("b");

        model.FocusTorrent("missing").Should().BeEquivalentTo(new ListSelection(1, [1]));
    }

    [Fact]
    public void Remember_IgnoresIndexesOutOfRange() {
        var model = new TorrentListModel();
        model.Update(Torrents.Many("a"));

        model.Remember(5, [-1, 3]);

        model.Update(Torrents.Many("a")).Should().BeEquivalentTo(ListSelection.None);
    }
}
