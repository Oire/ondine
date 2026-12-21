using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Ui;

public sealed class MainWindowTests: IDisposable {
    private MainWindowFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    /// <summary>Uses <paramref name="settings"/> for the window the test builds.</summary>
    private void UseSettings(AppSettings settings) {
        _fixture.Dispose();
        _fixture = new MainWindowFixture(settings);
    }

    private static AppSettings WithView(ViewSettings view) => new() { View = view };

    /// <summary>Builds and shows a window, runs <paramref name="body"/>, then destroys the window.</summary>
    private Task WithWindow(Func<MainWindow, Task> body, bool show = true) => Gui.Run(async () => {
        var window = _fixture.Create();
        try {
            if (show) {
                window.Show();
            }

            await body(window);
        } finally {
            window.Dispose();
        }

        // wxWidgets destroys a top-level window when it next goes idle.
        await Gui.WaitUntil(() => window.IsDisposed);
    });

    private Task WithWindow(Action<MainWindow> body) => WithWindow(window => {
        body(window);
        return Task.CompletedTask;
    });

    internal static string Heading(ListCtrl list, int column) {
        using var item = list.Columns[column];
        return item.Text;
    }

    [Fact]
    public Task MainWindow_BuildsOnTheGuiThread_AndScreenReadersCallItOndine() => WithWindow(window => {
        var info = AccessibilityInfo.Of(window);

        info.Name.Should().Be(App.Name, info.ToString());
    });

    [Fact]
    public Task MainWindow_HasOndinesIcon_InEverySize() => WithWindow(window => {
        // The title bar, the taskbar and Alt+Tab each take the size that fits.
        window.Icons.Select(static icon => icon.Width).Should().BeEquivalentTo([16, 20, 24, 32, 40, 48, 64, 256]);
    });

    [Fact]
    public Task MainWindow_IsDestroyedWithoutAnUnhandledException() => Gui.Run(async () => {
        var window = _fixture.Create();
        window.Show();

        window.Dispose();
        await Gui.WaitUntil(() => window.IsDisposed);

        // Gui.Run fails the test too, but saying it here keeps the point of the test visible.
        Gui.TakeUnhandled().Should().BeEmpty();
        Gui.TakeAssertions().Should().BeEmpty();
    });

    [Fact]
    public Task BringToFront_ShowsAndRestoresAMinimizedWindow() => WithWindow(window => {
        window.IsMinimized = true;
        window.Show();
        window.IsMinimized.Should().BeTrue("a copy started with --minimized opens minimized");

        window.BringToFront();

        window.IsShown.Should().BeTrue();
        window.IsMinimized.Should().BeFalse();
        return Task.CompletedTask;
    }, show: false);

    [Fact]
    public Task BringToFront_ShowsAHiddenWindow() => WithWindow(window => {
        window.IsShown.Should().BeFalse();

        window.BringToFront();

        window.IsShown.Should().BeTrue();
        return Task.CompletedTask;
    }, show: false);

    [Fact]
    public async Task MainWindow_CannotBeBuiltOffTheGuiThread() {
        var building = () => _fixture.Create();

        // The xunit runner's own thread is not the GUI thread, and wxKit refuses it.
        await Task.Run(() => building.Should().Throw<InvalidOperationException>());
    }

    [Fact]
    public Task TheList_IsAListNamedTorrents_AfterItsLabel() => WithWindow(window => {
        var info = AccessibilityInfo.Of(window.TorrentList);

        info.Role.Should().Be(AccessibleRole.List, info.ToString());
        info.Name.Should().Be("Torrents", info.ToString());
        window.ListLabel.Should().Be("T&orrents");
    });

    [Fact]
    public Task TheList_ShowsTheSnapshot() {
        _fixture.Service.Snapshot = [
            Torrents.Make("a", name: "Ubuntu 24.04", size: 6L * 1024 * 1024 * 1024),
            Torrents.Make("b", TorrentStatus.Seeding, name: "Debian", isComplete: true, progress: 1),
        ];

        return WithWindow(window => {
            var list = window.TorrentList;

            list.ItemCount.Should().Be(2);
            list.GetItemText(0).Should().Be("Ubuntu 24.04");
            list.GetItemText(1, 1).Should().Be("Seeding");
            list.CellText(0, ColumnId.Size).Should().Be("6 GB");
            list.FocusedItem.Should().Be(0, "the first row has the focus when the window opens");
        });
    }

    [Fact]
    public Task TheHeadings_FollowTheViewSettings_AndEachFitsItsText() {
        UseSettings(WithView(new ViewSettings { Columns = [ColumnId.Name, ColumnId.Ratio, ColumnId.DownloadSpeed] }));

        return WithWindow(window => {
            var list = window.TorrentList;

            list.Columns.Count.Should().Be(3);
            Enumerable.Range(0, 3).Select(column => Heading(list, column))
                .Should().Equal("Name", "Ratio", "Download speed");

            for (var column = 0; column < list.Columns.Count; column++) {
                var heading = Heading(list, column);
                list.GetColumnWidth(column).Should().BeGreaterThanOrEqualTo(
                    list.GetTextExtent(heading).Width,
                    $"the heading {heading} isn't cut off"
                );
            }
        });
    }

    [Fact]
    public Task EveryColumn_FitsItsHeading_InTheDefaultView() => WithWindow(window => {
        var list = window.TorrentList;

        list.Columns.Count.Should().Be(ViewSettings.DefaultColumns.Count);
        for (var column = 0; column < list.Columns.Count; column++) {
            var heading = Heading(list, column);
            list.GetColumnWidth(column).Should().BeGreaterThanOrEqualTo(list.GetTextExtent(heading).Width, heading);
        }
    });

    /// <summary>
    /// Each column is as wide as its heading or its widest sample value, whichever is wider, and not much wider:
    /// wxWidgets' "fit the heading" stretches a column to the whole list while it's the last one.
    /// </summary>
    private static void EachColumnFitsItsHeadingAndSamplesOnly(TorrentListView list) {
        list.Columns.Count.Should().BeGreaterThan(0);
        for (var column = 0; column < list.Columns.Count; column++) {
            var heading = Heading(list, column);
            var text = Columns.Samples(list.VisibleColumns[column]).Append(heading)
                .Max(sample => list.GetTextExtent(sample).Width);
            list.GetColumnWidth(column).Should().BeInRange(text, text + list.FromDip(48), heading);
        }
    }

    [Fact]
    public Task NoColumn_FillsTheList_WhenTheWindowOpens() => WithWindow(window => {
        window.Layout();

        EachColumnFitsItsHeadingAndSamplesOnly(window.TorrentList);
    });

    [Fact]
    public void TheSamples_HoldTheWidestTypicalValues() {
        using var culture = new CultureScope("en-US");

        Columns.Samples(ColumnId.Name).Should().BeEmpty("Name is widened to fit the names themselves");
        Columns.Samples(ColumnId.Status).Should().Contain(["Fetching details", "Downloading", "Blocked by VPN"]);
        Columns.Samples(ColumnId.Size).Should().Contain(["Unknown", "1023 bytes", "1023 MB", "99.9 GB", "9.99 GB"]);
        Columns.Samples(ColumnId.DownloadSpeed).Should().Contain(["1023 KB/s", "99.9 KB/s", "9.99 MB/s"]);
        Columns.Samples(ColumnId.Seeds).Should().Equal("9,999 of 9,999");
        Columns.Samples(ColumnId.Peers).Should().Equal("9,999 of 9,999");
        Columns.Samples(ColumnId.TimeLeft).Should().Contain(["Unknown", "25 days 23 hours", "23 hours 25 minutes"]);
        Columns.Samples(ColumnId.Progress).Should().Contain("99.9%");
        Columns.Samples(ColumnId.Ratio).Should().Equal("99.99");
    }

    /// <summary>
    /// The width the list view itself gives a column to show every one of <paramref name="values"/> whole
    /// (<c>LVSCW_AUTOSIZE</c>), measured in a list of its own with the same font, the values in a second column, as
    /// every column but Name is.
    /// </summary>
    private static int NativeWidth(Window parent, ListCtrl like, IEnumerable<string> values) {
        var probe = new ListView(parent, style: ListCtrlStyle.Report);
        try {
            if (like.Font is { } font) {
                probe.Font = font;
            }

            probe.AppendColumn(String.Empty, width: 50);
            probe.AppendColumn(String.Empty, width: 50);
            probe.AppendColumn(String.Empty, width: 50);
            var row = 0;
            foreach (var value in values) {
                probe.InsertItem(row, String.Empty);
                probe.SetItem(row, 1, value);
                row++;
            }

            // wxWidgets' wxLIST_AUTOSIZE: fit the values, whatever the heading.
            probe.SetColumnWidth(1, -1);
            return probe.GetColumnWidth(1);
        } finally {
            probe.Destroy();
        }
    }

    public static TheoryData<string> Languages() => new(Oire.Ondine.Utils.LanguageList.SupportedCodes);

    [Theory]
    [MemberData(nameof(Languages))]
    public Task NoSampleValue_IsCutOff_InAnyLanguage(string language) =>
        WindowCatalog.Run("MainWindow", language, show: true, (_, built) => {
            var window = built.Should().BeOfType<MainWindow>().Subject;
            var list = window.TorrentList;
            ApplyAllColumns(window);

            for (var column = 1; column < list.Columns.Count; column++) {
                var id = list.VisibleColumns[column];
                var samples = Columns.Samples(id).ToList();
                var cells = Enumerable.Range(0, list.Model.Rows.Count).Select(row => list.CellText(row, id));
                var needed = NativeWidth(window, list, [.. samples, .. cells]);
                list.GetColumnWidth(column).Should().BeGreaterThanOrEqualTo(needed,
                    $"{Heading(list, column)} shows {String.Join(", ", samples.Take(5))}... whole in {language}");
            }
        });

    /// <summary>Shows every column, so each one's width is checked.</summary>
    private static void ApplyAllColumns(MainWindow window) {
        if (window.TorrentList.Columns.Count < Enum.GetValues<ColumnId>().Length) {
            window.ApplyColumns(Enum.GetValues<ColumnId>());
        }
    }

    /// <summary>Columns shown, hidden and reordered: fewer, Name alone, and the defaults in another order.</summary>
    private static readonly ColumnId[][] ColumnChanges = [
        [ColumnId.Name, ColumnId.Ratio, ColumnId.Size],
        [ColumnId.Name],
        [ColumnId.Name, ColumnId.Peers, ColumnId.Status, ColumnId.Progress],
        [.. ViewSettings.DefaultColumns.Reverse()],
    ];

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task NoColumn_FillsTheList_AfterTheColumnsChange(int change) => WithWindow(window => {
        var columns = ColumnChanges[change];
        // At its full size, where a stretched column would show.
        window.Layout();
        var list = window.TorrentList;
        list.ClientSize.Width.Should().BeGreaterThan(list.FromDip(600));

        window.ApplyColumns(columns);

        list.Columns.Count.Should().Be(Columns.Arrange(columns).Count);
        EachColumnFitsItsHeadingAndSamplesOnly(list);
    });

    [Fact]
    public Task TheNameColumn_WidensToFitALongName() => WithWindow(window => {
        var list = window.TorrentList;
        list.StopUpdating();
        var before = list.GetColumnWidth(0);
        var name = new string('W', 80);

        _fixture.Service.Snapshot = [Torrents.Make("a", name: name)];
        list.RefreshNow();

        list.GetColumnWidth(0).Should().BeGreaterThan(before);
        list.GetColumnWidth(0).Should().BeGreaterThanOrEqualTo(list.GetTextExtent(name).Width);
    });

    [Fact]
    public Task EveryMenuItem_HasAMnemonic_UniqueOnItsLevel_AndEveryMenuHasTwoItemsOrMore() => WithWindow(window => {
        var levels = window.MenuLevels;

        levels.Select(static level => level.Name).Should().Contain(["Menu bar", "File", "Torrent", "View", "Help"]);

        foreach (var level in levels) {
            level.Labels.Count.Should().BeGreaterThanOrEqualTo(2, $"{level.Name} has more than one item");

            var mnemonics = level.Labels.Select(ColumnsDialogTests.Mnemonic).ToList();
            var labels = String.Join(", ", level.Labels);
            mnemonics.Should().NotContainNulls($"every label on {level.Name} has a mnemonic: {labels}");
            mnemonics.Should().OnlyHaveUniqueItems($"the mnemonics on {level.Name} differ: {labels}");
        }
    });

    [Fact]
    public Task TheMenus_HaveThePlannedShortcuts() => WithWindow(window => {
        var labels = window.MenuLevels.SelectMany(static level => level.Labels).ToList();

        labels.Should().Contain([
            "&Open torrent file...\tCtrl+O",
            "&Settings...\tCtrl+,",
            "E&xit\tCtrl+Q",
            "&Pause or resume\tCtrl+P",
            "&Remove...\tDelete",
            "Open download &folder\tCtrl+E",
            "User &manual\tF1",
            "&About Ondine\tShift+F1",
        ]);

        // Enter belongs to the list, which opens Details with it.
        labels.Should().Contain("&Details...");
    });

    [Fact]
    public Task SortBy_ListsAddedOrderThenTheVisibleColumns_ThenTheDirections() {
        UseSettings(WithView(new ViewSettings { Columns = [ColumnId.Name, ColumnId.Size] }));

        return WithWindow(window => {
            var sortBy = window.MenuLevels.Single(static level => level.Name == "View, Sort by");

            sortBy.Labels.Should().Equal("Added &order", "&Name", "Si&ze", "&Ascending", "Des&cending");
        });
    }

    [Fact]
    public Task EngineAndKillSwitchEvents_FromABackgroundThread_UpdateTheWindow() {
        var downloading = Torrents.Make("a", name: "Ubuntu");
        _fixture.Service.Snapshot = [downloading];

        return WithWindow(async window => {
            // Only the events refresh the list now, not the timer.
            window.TorrentList.StopUpdating();
            var seeding = downloading with { Status = TorrentStatus.Seeding, IsComplete = true, Progress = 1 };
            _fixture.Service.Snapshot = [seeding];

            await Task.Run(() => _fixture.Service.RaiseFinished(seeding));
            await Gui.WaitUntil(() => window.TorrentList.CellText(0, ColumnId.Status) == "Seeding");

            await Task.Run(() => _fixture.KillSwitch.Change(KillSwitchState.Blocked, "WireGuard is not connected"));
            await Gui.WaitUntil(() => window.StatusFields[2] == "Blocked: WireGuard is not connected");

            await Task.Run(() => _fixture.KillSwitch.Change(KillSwitchState.Protected));
            await Gui.WaitUntil(() => window.StatusFields[2] == "Protected by the VPN");

            _fixture.Service.Snapshot = [seeding with { Status = TorrentStatus.PausedMetered }];
            await Task.Run(() => _fixture.Service.RaiseFailed(seeding));
            await Task.Run(() => _fixture.Metered.Change(true));
            await Gui.WaitUntil(() => window.StatusFields[2] == "Protected by the VPN, Paused on a metered network");
        });
    }

    [Fact]
    public Task TheStatusBar_SaysNothingAboutAVpn_WithTheKillSwitchOff() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b");

        return WithWindow(window => {
            window.StatusFields.Should().HaveCount(StatusBarText.FieldCount);
            window.StatusFields[0].Should().Be("2 torrents");
            window.StatusFields[2].Should().BeEmpty();
        });
    }

    [Fact]
    public Task WithTheShowFilterSetToSeeding_TheListIsNamedTorrentsSeeding() {
        UseSettings(WithView(new ViewSettings { Filter = ListFilter.Seeding }));
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Seeding, isComplete: true)];

        return WithWindow(window => {
            AccessibilityInfo.Of(window.TorrentList).Name.Should().Be("Torrents: Seeding");
            window.ListLabel.Should().Be("T&orrents: Seeding");
            window.TorrentList.ItemCount.Should().Be(1);
            window.StatusFields[0].Should().Be("Showing 1 of 2");
        });
    }

    [Fact]
    public Task SetFilter_RenamesTheList_SavesTheChoice_AndAnnouncesIt() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Paused)];

        return WithWindow(window => {
            window.SetFilter(ListFilter.Paused);

            AccessibilityInfo.Of(window.TorrentList).Name.Should().Be("Torrents: Paused");
            window.TorrentList.ItemCount.Should().Be(1);
            window.Announcer.LastMessage.Should().Be("Showing Paused, 1 torrent");
            _fixture.Settings.ReadBack().View.Filter.Should().Be(ListFilter.Paused);

            window.SetFilter(ListFilter.All);

            AccessibilityInfo.Of(window.TorrentList).Name.Should().Be("Torrents");
            window.Announcer.LastMessage.Should().Be("Showing All, 2 torrents");
        });
    }

    [Fact]
    public Task AColumnClick_SortsAscending_AndASecondClickReversesIt() {
        _fixture.Service.Snapshot = [Torrents.Make("big", size: 1000), Torrents.Make("small", size: 10)];

        return WithWindow(window => {
            var size = window.TorrentList.VisibleColumns.ToList().IndexOf(ColumnId.Size);

            window.SortByColumnAt(size);

            window.TorrentList.GetItemText(0).Should().Be("small");
            window.Announcer.LastMessage.Should().Be("Sorted by Size, ascending");
            _fixture.Settings.ReadBack().View.Should().BeEquivalentTo(new {
                SortBy = (ColumnId?)ColumnId.Size,
                SortDirection = SortDirection.Ascending,
            });

            window.SortByColumnAt(size);

            window.TorrentList.GetItemText(0).Should().Be("big");
            window.Announcer.LastMessage.Should().Be("Sorted by Size, descending");
            _fixture.Settings.ReadBack().View.SortDirection.Should().Be(SortDirection.Descending);
        });
    }

    [Fact]
    public Task SortingInTheAddedOrder_IsAnnounced() => WithWindow(window => {
        window.SetSort(null, SortDirection.Ascending);
        window.Announcer.LastMessage.Should().Be("Sorted in the order added");

        window.SetSort(null, SortDirection.Descending);
        window.Announcer.LastMessage.Should().Be("Sorted in the order added, newest first");
        _fixture.Settings.ReadBack().View.SortBy.Should().BeNull();
    });

    [Fact]
    public Task TheSavedSort_AppliesAtStartup_AndAgainOnceTheTorrentsAreRestored() {
        UseSettings(WithView(new ViewSettings { SortBy = ColumnId.Size, SortDirection = SortDirection.Descending }));
        _fixture.Service.Snapshot = [Torrents.Make("small", size: 10), Torrents.Make("big", size: 1000)];

        return WithWindow(window => {
            window.TorrentList.StopUpdating();
            window.TorrentList.GetItemText(0).Should().Be("big");

            // The restore adds torrents after the window opened; they come at the end until the saved sort again.
            _fixture.Service.Snapshot = [.. _fixture.Service.Snapshot, Torrents.Make("huge", size: 5000)];
            window.TorrentList.RefreshNow();
            window.TorrentList.GetItemText(2).Should().Be("huge");

            window.SortAsSaved();

            window.TorrentList.GetItemText(0).Should().Be("huge");
        });
    }

    [Fact]
    public Task ChoosingColumns_ThenCancel_ChangesNothing() => WithWindow(window => {
        var before = _fixture.Settings.ReadBack().View.Columns;
        window.ShowModalDialog = dialog => {
            ((ColumnsDialog)dialog).ColumnList.CheckItem(1, false);
            return StandardId.Cancel;
        };

        window.ChooseColumns();

        _fixture.Settings.ReadBack().View.Columns.Should().Equal(before);
        window.TorrentList.VisibleColumns.Should().Equal(before);
        window.TorrentList.Columns.Count.Should().Be(before.Count);
    });

    [Fact]
    public Task ChoosingColumns_ThenOk_SavesThem_AndRebuildsTheListAndTheSortByMenu() => WithWindow(window => {
        window.ShowModalDialog = dialog => {
            var columns = (ColumnsDialog)dialog;

            // Hides Status, then moves Ratio to just below Name.
            columns.ColumnList.CheckItem(1, false);
            columns.ColumnList.FocusedItem = 9;
            for (var move = 0; move < 8; move++) {
                columns.MoveUp();
            }

            return StandardId.Ok;
        };

        window.ChooseColumns();

        ColumnId[] expected = [
            ColumnId.Name, ColumnId.Ratio, ColumnId.Progress, ColumnId.Size, ColumnId.DownloadSpeed,
            ColumnId.UploadSpeed, ColumnId.Seeds, ColumnId.Peers, ColumnId.TimeLeft,
        ];
        _fixture.Settings.ReadBack().View.Columns.Should().Equal(expected);
        window.TorrentList.VisibleColumns.Should().Equal(expected);
        Heading(window.TorrentList, 1).Should().Be("Ratio");
        window.MenuLevels.Single(static level => level.Name == "View, Sort by").Labels
            .Should().NotContain("S&tatus").And.Contain("Rat&io");
    });

    [Fact]
    public Task HidingTheSortedColumn_PutsTheListBackInTheAddedOrder() {
        UseSettings(WithView(new ViewSettings { SortBy = ColumnId.Size }));
        _fixture.Service.Snapshot = [Torrents.Make("big", size: 1000), Torrents.Make("small", size: 10)];

        return WithWindow(window => {
            window.TorrentList.GetItemText(0).Should().Be("small");

            window.ApplyColumns([ColumnId.Name, ColumnId.Status]);

            window.TorrentList.GetItemText(0).Should().Be("big");
            _fixture.Settings.ReadBack().View.SortBy.Should().BeNull();
        });
    }

    [Fact]
    public Task AfterTheWindowIsDisposed_ItsHandlersAreGone_AndTheEventsCauseNoError() => Gui.Run(async () => {
        var window = _fixture.Create();
        window.Show();
        _fixture.HandlerCount.Should().Be(5, "three engine events, the kill switch and the metered state");

        window.Dispose();
        await Gui.WaitUntil(() => window.IsDisposed);

        _fixture.HandlerCount.Should().Be(0);
        var torrent = Torrents.Make("a");
        await Task.Run(() => {
            _fixture.Service.RaiseAdded(torrent);
            _fixture.Service.RaiseFinished(torrent);
            _fixture.Service.RaiseFailed(torrent);
            _fixture.KillSwitch.Change(KillSwitchState.Blocked);
            _fixture.Metered.Change(true);
        });

        // Anything posted would have run by now.
        await Task.Delay(100);
        Gui.TakeUnhandled().Should().BeEmpty();
    });

    [Fact]
    public Task ClosingTheWindow_RemovesItsHandlersToo() => Gui.Run(async () => {
        var window = _fixture.Create();
        window.Show();

        window.Close();
        await Gui.WaitUntil(() => window.IsDisposed);

        _fixture.HandlerCount.Should().Be(0);
    });

    [Fact]
    public Task AnEventPostedJustBeforeTheWindowGoes_IsDropped() => Gui.Run(async () => {
        var window = _fixture.Create();
        window.Show();

        // Posted while the window is alive, run after it's gone.
        _fixture.Service.RaiseFinished(Torrents.Make("a"));
        _fixture.KillSwitch.Change(KillSwitchState.Protected);
        window.Dispose();

        await Gui.WaitUntil(() => window.IsDisposed);
        await Task.Delay(100);
        Gui.TakeUnhandled().Should().BeEmpty();
    });
}
