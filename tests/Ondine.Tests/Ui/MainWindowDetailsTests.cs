using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>Opening the Details dialog: Torrent, then Details, and Enter on a row.</summary>
public sealed class MainWindowDetailsTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    /// <summary>Builds and shows a window, runs <paramref name="body"/>, then destroys the window.</summary>
    private Task WithWindow(Func<MainWindow, Task> body) => Gui.Run(async () => {
        var window = _fixture.Create();
        try {
            window.TorrentList.StopUpdating();
            window.Show();
            await body(window);
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    private Task WithWindow(Action<MainWindow> body) => WithWindow(window => {
        body(window);
        return Task.CompletedTask;
    });

    /// <summary>What each Details dialog showed (its title, the Name field, how many peers), read while it was open.</summary>
    private static List<(string Title, string Name, int Peers)> CaptureDetails(MainWindow window) {
        List<(string, string, int)> shown = [];
        window.ShowModalDialog = dialog => {
            var details = dialog.Should().BeOfType<DetailsDialog>().Subject;
            shown.Add((details.Title, details.NameField.Value, details.PeerList.ItemCount));
            return StandardId.Close;
        };
        return shown;
    }

    [Fact]
    public Task TorrentDetails_OpensTheDialogOfTheFocusedTorrent() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu 24.04"), Torrents.Make("b", name: "Debian 13")];
        _fixture.Service.PeerList = [new PeerDetails { Address = "203.0.113.5:6881" }];

        return WithWindow(window => {
            window.TorrentList.FocusTorrent("b");
            var shown = CaptureDetails(window);
            var details = window.MenuItemsOf("Torrent").Single(static item => item.Label == "&Details...");

            // Through wxWidgets' own handling of the menu command.
            WindowMessages.ChooseMenuItem(window.NativeHandle, details.Id);

            shown.Should().Equal(("Debian 13", "Debian 13", 1));
            _fixture.Service.PeerReads.Should().Equal("b");
        });
    }

    [Fact]
    public Task Enter_OnARow_OpensItsDetails() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");

        return WithWindow(window => {
            window.TorrentList.FocusTorrent("c");
            var shown = CaptureDetails(window);

            // The list's own Enter, which wxWidgets turns into ItemActivated.
            WindowMessages.PressKey(window.TorrentList.NativeHandle, WindowMessages.Enter);

            shown.Select(static dialog => dialog.Title).Should().Equal("c");
        });
    }

    [Fact]
    public Task Enter_OnAFocusedRowThatIsntSelected_OpensItsDetails() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");

        return WithWindow(window => {
            var list = window.TorrentList;
            list.FocusTorrent("b");
            list.Select(1, on: false);
            list.SelectedTorrents.Should().BeEmpty();
            list.FocusedItem.Should().Be(1);
            var shown = CaptureDetails(window);

            // wxWidgets turns Enter into ItemActivated only while a row is selected.
            WindowMessages.PressKey(list.NativeHandle, WindowMessages.Enter);

            shown.Select(static dialog => dialog.Title).Should().Equal("b");
        });
    }

    [Fact]
    public Task Space_OnASelectedRow_DoesntOpenItsDetails() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");

        return WithWindow(window => {
            var list = window.TorrentList;
            list.FocusTorrent("b");
            var shown = CaptureDetails(window);

            // wxWidgets turns Space into ItemActivated too, while a row is selected.
            WindowMessages.TypeSpace(list.NativeHandle);

            shown.Should().BeEmpty();
            list.SelectedTorrents.Select(static torrent => torrent.Id).Should().Equal("b");
            list.FocusedItem.Should().Be(1);
        });
    }

    [Fact]
    public Task Space_OnAFocusedRowThatIsntSelected_SelectsItWithoutOpeningItsDetails() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");

        return WithWindow(window => {
            var list = window.TorrentList;
            list.FocusTorrent("c");
            list.Select(2, on: false);
            var shown = CaptureDetails(window);

            WindowMessages.TypeSpace(list.NativeHandle);

            shown.Should().BeEmpty();
            list.SelectedTorrents.Select(static torrent => torrent.Id).Should().Equal("c");
        });
    }

    [Fact]
    public Task DoubleClick_OnARow_OpensItsDetails() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");

        return WithWindow(window => {
            var list = window.TorrentList;
            list.FocusTorrent("a");
            var shown = CaptureDetails(window);
            list.TryGetItemRect(2, out var row).Should().BeTrue();

            WindowMessages.DoubleClick(list.NativeHandle, row.X + (row.Width / 4), row.Y + (row.Height / 2));

            shown.Select(static dialog => dialog.Title).Should().Equal("c");
        });
    }

    [Fact]
    public Task DoubleClick_AfterSpace_StillOpensDetails() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b");

        return WithWindow(window => {
            var list = window.TorrentList;
            list.FocusTorrent("a");
            list.Select(0, on: false);
            var shown = CaptureDetails(window);

            // With nothing selected, Space reaches the list as a plain key, not as ItemActivated.
            WindowMessages.TypeSpace(list.NativeHandle);
            list.TryGetItemRect(1, out var row).Should().BeTrue();
            WindowMessages.DoubleClick(list.NativeHandle, row.X + (row.Width / 4), row.Y + (row.Height / 2));

            shown.Select(static dialog => dialog.Title).Should().Equal("b");
        });
    }

    [Fact]
    public Task WithSeveralSelected_TheFocusedOnesDetailsOpen() {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");

        return WithWindow(async window => {
            window.TorrentList.FocusTorrent("b");
            window.TorrentList.Select(0, on: true);
            window.TorrentList.Select(2, on: true);
            var shown = CaptureDetails(window);

            await window.ShowDetailsAsync();

            shown.Select(static dialog => dialog.Title).Should().Equal("b");
        });
    }

    [Fact]
    public Task Details_WithNoTorrent_SaysSo() => WithWindow(async window => {
        var shown = CaptureDetails(window);

        await window.ShowDetailsAsync();

        shown.Should().BeEmpty();
        window.Announcer.LastMessage.Should().Be("No torrent is selected.");
    });

    [Fact]
    public Task Details_OfATorrentRemovedMeanwhile_SaysItsGone() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu 24.04")];
        _fixture.Service.OnGetDetails = static _ => null;

        return WithWindow(async window => {
            window.TorrentList.FocusTorrent("a");
            var shown = CaptureDetails(window);

            await window.ShowDetailsAsync();

            shown.Should().BeEmpty();
            window.Announcer.LastMessage.Should().Be("Ubuntu 24.04 is no longer in the list.");
            _fixture.Service.PeerReads.Should().BeEmpty();
        });
    }

    [Fact]
    public Task Details_ThatCantBeRead_AreShownAsAnError() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu 24.04")];
        _fixture.Service.OnGetDetails = static _ => throw new InvalidOperationException("The engine is gone.");

        return WithWindow(async window => {
            window.TorrentList.FocusTorrent("a");
            List<ShownMessage> shown = [];
            window.ShowModalDialog = dialog => {
                var box = dialog.Should().BeOfType<MessageDialog>().Subject;
                shown.Add(new ShownMessage(box.Message, box.MessageDialogStyle));
                return StandardId.Ok;
            };

            await window.ShowDetailsAsync();

            shown.Should().ContainSingle().Which.Message.Should().Be("Can't show the details of Ubuntu 24.04.");
            shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
        });
    }
}
