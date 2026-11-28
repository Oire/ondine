using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>The four ways torrents reach the main window: Ctrl+V, File, then Open, dropping, and other programs.</summary>
public sealed class MainWindowAddTests: IDisposable {
    private const string Folder = @"C:\Downloads";
    private const string Ubuntu = "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=Ubuntu";
    private const string Debian = "magnet:?xt=urn:btih:89abcdef0123456789abcdef0123456789abcdef&dn=Debian";

    private MainWindowFixture _fixture = new(WithGeneral(new GeneralSettings { DownloadFolder = Folder }));

    public void Dispose() => _fixture.Dispose();

    private static AppSettings WithGeneral(GeneralSettings general) => new() { General = general };

    private void UseSettings(AppSettings settings) {
        _fixture.Dispose();
        _fixture = new MainWindowFixture(settings);
    }

    private static ParsedInput Input(int ignored, params AddRequest[] requests) => new(requests, ignored, false);

    /// <summary>Builds and shows a window, runs <paramref name="body"/>, then destroys the window.</summary>
    private Task WithWindow(Func<MainWindow, Task> body, TorrentAdder? adds = null) => Gui.Run(async () => {
        var window = _fixture.Create(adds);
        try {
            window.TorrentList.StopUpdating();
            window.Show();
            await body(window);
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public void CtrlV_IsThePasteKey_AndNothingElse() {
        MainWindow.IsPasteKey((KeyCode)'V', KeyModifiers.Control).Should().BeTrue();
        MainWindow.IsPasteKey((KeyCode)'V', KeyModifiers.Control | KeyModifiers.Shift).Should().BeFalse();
        MainWindow.IsPasteKey((KeyCode)'V', KeyModifiers.None).Should().BeFalse();
        MainWindow.IsPasteKey((KeyCode)'C', KeyModifiers.Control).Should().BeFalse();
    }

    [Fact]
    public Task Pasting_AMagnetLink_AddsItToTheDownloadFolder_FocusesItAndAnnouncesIt() {
        _fixture.Service.Snapshot = Torrents.Many("old");

        return WithWindow(async window => {
            window.ClipboardInput = static () => InputParser.ParseText(Ubuntu);

            await window.PasteFromClipboardAsync();

            _fixture.Service.AddCalls.Should().Equal(new AddCall(AddRequestKind.Magnet, Ubuntu, Folder, null));
            window.TorrentList.ItemCount.Should().Be(2);
            window.TorrentList.FocusedTorrent!.Id.Should().Be("added-1");
            window.TorrentList.SelectedTorrents.Select(static torrent => torrent.Id).Should().Equal("added-1");
            window.Announcer.LastMessage.Should().Be("Added Ubuntu");
        });
    }

    [Fact]
    public Task Pasting_TorrentFilesCopiedInExplorer_AddsEachAndFocusesTheFirst() => WithWindow(async window => {
        window.ClipboardInput = static () => InputParser.ParsePaths([@"C:\a.torrent", @"C:\b.torrent", @"C:\c.txt"]);

        await window.PasteFromClipboardAsync();

        _fixture.Service.AddCalls.Select(static call => call.Value).Should().Equal(@"C:\a.torrent", @"C:\b.torrent");
        window.TorrentList.FocusedTorrent!.Id.Should().Be("added-1");
        window.Announcer.LastMessage.Should().Be("Added 2 torrents. 1 item was not a torrent and was skipped");
    });

    [Fact]
    public Task Pasting_WithNoTorrentOnTheClipboard_SaysSo() => WithWindow(async window => {
        window.ClipboardInput = static () => InputParser.ParseText("just some text");

        await window.PasteFromClipboardAsync();

        _fixture.Service.AddCalls.Should().BeEmpty();
        window.Announcer.LastMessage.Should().Be("The clipboard has no magnet link or torrent file.");
    });

    [Fact]
    public Task Dropping_AddsTheTorrentFilesAmongTheFiles() => WithWindow(async window => {
        await window.AddDroppedFilesAsync([@"C:\photo.jpg", @"C:\Linux.TORRENT"]);

        _fixture.Service.AddCalls.Should().Equal(
            new AddCall(AddRequestKind.TorrentFile, @"C:\Linux.TORRENT", Folder, null));
        window.Announcer.LastMessage.Should().Be("Added Linux. 1 item was not a torrent and was skipped");
    });

    [Fact]
    public Task AnInvalidItem_IsShownInAMessage_AndTheValidOnesAreStillAdded() {
        _fixture.Service.OnAdd = static call => call.Value == Debian
            ? AddResult.Invalid("This isn't a valid magnet link.")
            : AddResult.Added("ubuntu", "Ubuntu");

        return WithWindow(async window => {
            List<(string Message, MessageDialogStyle Style)> shown = [];
            window.ShowModalDialog = dialog => {
                var box = dialog.Should().BeOfType<MessageDialog>().Subject;
                shown.Add((box.Message, box.MessageDialogStyle));
                return StandardId.Ok;
            };

            await window.AddAsync(Input(0, AddRequest.Magnet(Debian), AddRequest.Magnet(Ubuntu)));

            shown.Should().ContainSingle().Which.Message.Should().Be("This isn't a valid magnet link.");
            shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
            window.Announcer.LastMessage.Should().Be("Added Ubuntu");
            _fixture.Service.Snapshot.Select(static torrent => torrent.Id).Should().Equal("ubuntu");
        });
    }

    [Fact]
    public Task ATorrentThatDoesNotFit_IsShownWithBothSizes() {
        const long gigabyte = 1024L * 1024 * 1024;
        _fixture.Service.OnAdd = static _ =>
            AddResult.NotEnoughSpace("Ubuntu", new DiskSpaceShortage(18 * gigabyte, 7 * gigabyte, "D:"));

        return WithWindow(async window => {
            string? message = null;
            window.ShowModalDialog = dialog => {
                message = ((MessageDialog)dialog).Message;
                return StandardId.Ok;
            };

            await window.AddAsync(Input(0, AddRequest.Magnet(Ubuntu)));

            message.Should().Be("Not enough disk space for Ubuntu: needs 18 GB, 7 GB free on D:");
            window.Announcer.LastMessage.Should().BeNull("nothing was added, and the message said why");
        });
    }

    [Fact]
    public Task ATorrentAlreadyInTheList_GetsTheFocus_AndIsAnnounced() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("ubuntu", name: "Ubuntu")];
        _fixture.Service.OnAdd = static _ => AddResult.AlreadyPresent("ubuntu", "Ubuntu");

        return WithWindow(async window => {
            window.TorrentList.FocusedTorrent!.Id.Should().Be("a");

            await window.AddAsync(Input(0, AddRequest.Magnet(Ubuntu)));

            window.TorrentList.FocusedTorrent!.Id.Should().Be("ubuntu");
            window.Announcer.LastMessage.Should().Be("Already in the list: Ubuntu");
        });
    }

    [Fact]
    public Task ANewTorrentTheFilterHides_ShowsEveryTorrentToFocusIt() {
        UseSettings(new AppSettings {
            General = new GeneralSettings { DownloadFolder = Folder },
            View = new ViewSettings { Filter = ListFilter.Seeding },
        });

        return WithWindow(async window => {
            await window.AddAsync(Input(0, AddRequest.Magnet(Ubuntu)));

            window.TorrentList.Model.Filter.Should().Be(ListFilter.All);
            window.ListLabel.Should().Be("T&orrents");
            window.TorrentList.FocusedTorrent!.Id.Should().Be("added-1");
            window.Announcer.LastMessage.Should().Be("Added Ubuntu");
        });
    }

    [Fact]
    public Task WithAskBeforeAdding_EachTorrentGetsTheDialogInTurn_AndCancelSkipsIt() {
        UseSettings(WithGeneral(new GeneralSettings { DownloadFolder = Folder, AskBeforeAdding = true }));

        return WithWindow(async window => {
            List<string> titles = [];
            window.ShowModalDialog = dialog => {
                var add = dialog.Should().BeOfType<AddTorrentDialog>().Subject;
                titles.Add(add.Title);
                if (titles.Count == 1) {
                    return StandardId.Cancel;
                }

                add.FolderField.Value = @"D:\Linux";
                add.FileList!.CheckItem(1, false);
                return StandardId.Ok;
            };

            await window.AddAsync(Input(0, AddRequest.Magnet(Ubuntu), AddRequest.TorrentFile(@"C:\fedora.torrent")));

            titles.Should().Equal("Add torrent 1 of 2: Ubuntu", "Add torrent 2 of 2: fedora");
            _fixture.Service.AddCalls.Should().ContainSingle()
                .Which.Should().BeEquivalentTo(new {
                    Kind = AddRequestKind.TorrentFile,
                    Value = @"C:\fedora.torrent",
                    Folder = @"D:\Linux",
                    SkippedFiles = new HashSet<int> { 1 },
                });
            window.Announcer.LastMessage.Should().Be("Added fedora");
        });
    }

    [Fact]
    public Task OpenTorrentFile_IsOnTheFileMenu_AndOpensTorrentFilesOnly() => WithWindow(async window => {
        FileDialog? opened = null;
        string? wildcard = null;
        window.ShowModalDialog = dialog => {
            opened = dialog.Should().BeOfType<FileDialog>().Subject;
            wildcard = opened.Wildcard;
            return StandardId.Cancel;
        };

        await window.OpenTorrentFilesAsync();

        opened.Should().NotBeNull();
        wildcard.Should().Be("Torrent files (*.torrent)|*.torrent");
        _fixture.Service.AddCalls.Should().BeEmpty("the dialog was canceled");
        window.MenuLevels.Single(static level => level.Name == "File").Labels
            .Should().Contain("&Open torrent file...\tCtrl+O");
    });

    [Fact]
    public Task TheRequestsOndineStartedWith_AreAddedOnce_EvenAfterARebuild() {
        var adds = new TorrentAdder(_fixture.Service, Input(0, AddRequest.Magnet(Ubuntu)));
        var host = _fixture.CreateHost(adds);

        return Gui.Run(async () => {
            var first = host.Create();
            try {
                first.Show();
                await first.AddInitialRequestsAsync();
                first.TorrentList.FocusedTorrent!.Id.Should().Be("added-1");
                first.Announcer.LastMessage.Should().Be("Added Ubuntu");

                var rebuilt = host.Rebuild();
                await rebuilt.AddInitialRequestsAsync();

                _fixture.Service.AddCalls.Should().ContainSingle();
                rebuilt.Announcer.LastMessage.Should().BeNull();
            } finally {
                host.Current?.Dispose();
            }

            await Gui.WaitUntil(() => first.IsDestroyed);
        });
    }

    [Fact]
    public Task AddingAfterTheWindowWent_ChangesNothing() => Gui.Run(async () => {
        var window = _fixture.Create();
        window.Show();
        window.Dispose();
        await Gui.WaitUntil(() => window.IsDestroyed);

        await window.AddAsync(Input(0, AddRequest.Magnet(Ubuntu)));

        _fixture.Service.AddCalls.Should().ContainSingle("the torrent is added even so");
        Gui.TakeUnhandled().Should().BeEmpty();
    });
}
