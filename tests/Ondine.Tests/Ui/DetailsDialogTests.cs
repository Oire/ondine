using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

public sealed class DetailsDialogTests {
    private const string Id = "0123456789abcdef0123456789abcdef01234567";

    private readonly FakeTorrentService _service = new();

    private static TorrentDetails Details(
        string name = "Ubuntu 24.04",
        bool hasMetadata = true,
        IReadOnlyList<TrackerDetails>? trackers = null,
        IReadOnlyList<FileDetails>? files = null
    ) => new() {
        Id = Id,
        Name = name,
        SavePath = @"C:\Downloads",
        Size = 5L * 1024 * 1024 * 1024,
        Added = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero),
        InfoHash = Id,
        Comment = "Desktop image\nfor amd64",
        HasMetadata = hasMetadata,
        Trackers = trackers ?? [
            new TrackerDetails("udp://tracker.example.org:1337/announce", TrackerStatus.Working),
            new TrackerDetails("https://tracker.example.net/announce", TrackerStatus.Offline, "Connection refused"),
        ],
        Files = files ?? [
            new FileDetails(@"Season 1\Episode.mkv", 2048, 0.5),
            new FileDetails(@"Season 1\Extras\Interview.mkv", 1024, 1),
            new FileDetails("readme.txt", 10, 0, IsSkipped: true),
        ],
    };

    private static PeerDetails Peer(string address, long down = 0, string client = "qBittorrent") => new() {
        Address = address,
        Client = client,
        Direction = PeerDirection.Outgoing,
        Progress = 0.25,
        DownloadRate = down,
        UploadRate = 2048,
        IsSeed = false,
    };

    private static IReadOnlyList<PeerDetails> Peers(int count) =>
        [.. Enumerable.Range(1, count).Select(static index => Peer($"203.0.113.{index}:6881"))];

    private DetailsDialog Create(Window parent, TorrentDetails? details = null, IReadOnlyList<PeerDetails>? peers = null) =>
        new(parent, _service, details ?? Details(), peers ?? []);

    [Fact]
    public Task TheTabs_AreGeneralFilesAndPeers() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        dialog.Pages.Pages.Count.Should().Be(3);
        Enumerable.Range(0, 3).Select(dialog.Pages.GetPageText).Should().Equal("General", "Files", "Peers");
        dialog.Pages.SelectedIndex.Should().Be(0, "it opens on General");
    });

    [Fact]
    public Task TheTitle_IsTheTorrentsName() => Gui.WithFrame(frame => {
        using (var named = Create(frame)) {
            named.Title.Should().Be("Ubuntu 24.04");
            AccessibilityInfo.Of(named).Name.Should().Be("Ubuntu 24.04");
        }

        using var unnamed = Create(frame, Details(name: ""));
        unnamed.Title.Should().Be("Name not known yet");
    });

    [Fact]
    public Task EveryGeneralField_HasALabelJustBeforeIt_AndIsReadOnly() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);
        (TextCtrl Field, string Label, string Value)[] fields = [
            (dialog.NameField, "&Name:", "Ubuntu 24.04"),
            (dialog.FolderField, "Fol&der:", @"C:\Downloads"),
            (dialog.SizeField, "&Size:", "5 GB"),
            (dialog.AddedField, "&Added:", Formatting.Date(Details().Added)),
            (dialog.InfoHashField, "Info &hash:", Id),
            (dialog.CommentField, "&Comment:", "Desktop image for amd64"),
        ];

        var page = dialog.Pages.Pages[0];
        var children = page.Children.ToList();
        foreach (var (field, label, value) in fields.Append((dialog.TrackersField, "&Trackers:", dialog.TrackersField.Value))) {
            children[children.IndexOf(field) - 1].Should().BeOfType<StaticText>().Which.Label.Should().Be(label);
            var info = AccessibilityInfo.Of(field);
            info.Name.Should().Be(label.Replace("&", "", StringComparison.Ordinal), info.ToString());
            info.Role.Should().Be(AccessibleRole.Text, info.ToString());
            field.IsEditable.Should().BeFalse(label);
            field.CanAcceptFocusFromKeyboard.Should().BeTrue($"Tab reaches {label}");
            field.Value.Should().Be(value, label);
        }
    });

    [Fact]
    public Task Tab_MovesThroughEveryGeneralField_InOrder() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        dialog.Show();
        dialog.Raise();
        await Gui.WaitUntil(() => dialog.IsShownOnScreen);
        dialog.NameField.SetFocus();
        await Gui.WaitUntil(() => ReferenceEquals(Window.FindFocus(), dialog.NameField));

        // Through wxWidgets' own handling of the key, as the user presses it.
        TextCtrl[] next = [
            dialog.FolderField, dialog.SizeField, dialog.AddedField, dialog.InfoHashField, dialog.CommentField,
            dialog.TrackersField,
        ];
        foreach (var field in next) {
            var from = Window.FindFocus()!;
            WindowMessages.PostKeyDown(from.NativeHandle, WindowMessages.Tab);
            await Gui.WaitUntil(() => !ReferenceEquals(Window.FindFocus(), from));
            Window.FindFocus().Should().BeSameAs(field, $"Tab from {AccessibilityInfo.Of(from).Name}");
        }
    });

    [Fact]
    public Task TheTrackers_AreListedOnePerLine_WithTheirStatus() => Gui.WithFrame(frame => {
        using (var dialog = Create(frame)) {
            dialog.TrackersField.IsMultiLine.Should().BeTrue();
            dialog.TrackersField.GetLineText(0).Should().Be("udp://tracker.example.org:1337/announce: Working");
            dialog.TrackersField.GetLineText(1)
                .Should().Be("https://tracker.example.net/announce: Offline (Connection refused)");
        }

        using var none = Create(frame, Details(trackers: []));
        none.TrackersField.Value.Should().Be("No trackers");
    });

    [Fact]
    public Task AMagnetLinkWithoutDetails_HasAnUnknownSizeAndNoFiles() => Gui.WithFrame(frame => {
        using var dialog = Create(frame, Details(hasMetadata: false, files: []));

        dialog.SizeField.Value.Should().Be("Unknown");
        dialog.FileList.ItemCount.Should().Be(0);
    });

    [Fact]
    public Task TheTwoLists_HaveNames() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        var files = AccessibilityInfo.Of(dialog.FileList);
        files.Name.Should().Be("Files", files.ToString());
        files.Role.Should().Be(AccessibleRole.List, files.ToString());

        var peers = AccessibilityInfo.Of(dialog.PeerList);
        peers.Name.Should().Be("Peers", peers.ToString());
        peers.Role.Should().Be(AccessibleRole.List, peers.ToString());

        var refresh = AccessibilityInfo.Of(dialog.RefreshButton);
        refresh.Name.Should().Be("Refresh", refresh.ToString());
        refresh.Role.Should().Be(AccessibleRole.PushButton, refresh.ToString());

        // The visible labels, each just before its list.
        foreach (var (list, label) in new[] { (dialog.FileList, "&Files:"), (dialog.PeerList, "&Peers:") }) {
            var siblings = list.Parent!.Children.ToList();
            siblings[siblings.IndexOf(list) - 1].Should().BeOfType<StaticText>().Which.Label.Should().Be(label);
        }
    });

    [Fact]
    public Task EveryColumn_FitsItsHeadingAndCells_WithoutFillingTheList() => Gui.WithFrame(frame => {
        using var dialog = Create(frame, peers: [Peer("203.0.113.5:51413")]);

        foreach (var list in new[] { dialog.FileList, dialog.PeerList }) {
            for (var column = 0; column < list.Columns.Count; column++) {
                var heading = MainWindowTests.Heading(list, column);
                var width = list.GetColumnWidth(column);
                width.Should().BeGreaterThan(dialog.GetTextExtent(heading).Width, heading);
                for (var row = 0; row < list.ItemCount; row++) {
                    width.Should().BeGreaterThan(dialog.GetTextExtent(list.GetItemText(row, column)).Width, heading);
                }
            }
        }

        // A column made to fit its heading while it's the last one would fill the whole list.
        var address = dialog.PeerList.GetColumnWidth(0);
        address.Should().BeLessThan(dialog.GetTextExtent("[2001:db8:ffff:ffff::1]:65535").Width + dialog.FromDip(40));
    });

    [Fact]
    public Task TheMnemonics_DifferFromEachOther() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        var labels = Enumerable.Range(0, dialog.Pages.Pages.Count)
            .SelectMany(page => dialog.Pages.Pages[page].Children)
            .Concat(dialog.Children)
            .Select(static child => child switch {
                StaticText text => text.Label,
                Button button => button.Label,
                _ => null,
            })
            .OfType<string>()
            .ToList();
        var mnemonics = labels.Select(ColumnsDialogTests.Mnemonic).OfType<char>().ToList();

        mnemonics.Should().Contain(['N', 'D', 'S', 'A', 'H', 'C', 'T', 'F', 'P', 'R']);
        mnemonics.Should().OnlyHaveUniqueItems(String.Join(", ", labels));
    });

    [Fact]
    public Task TheFiles_ShowTheirFullPathsSizesAndProgress() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);
        var list = dialog.FileList;

        Enumerable.Range(0, 3).Select(row => list.GetItemText(row)).Should().Equal(
            @"Season 1\Episode.mkv",
            @"Season 1\Extras\Interview.mkv",
            "readme.txt"
        );
        list.GetItemText(0, 1).Should().Be("2 KB");
        list.GetItemText(0, 2).Should().Be("50.0%");
        list.GetItemText(1, 2).Should().Be("100%");
        list.GetItemText(2, 2).Should().Be("Skipped");
    });

    [Fact]
    public Task ThePeers_ShowWhatWasReadWhenTheDialogOpened() => Gui.WithFrame(frame => {
        PeerDetails seed = new() {
            Address = "[2001:db8::1]:6881",
            Direction = PeerDirection.Incoming,
            Progress = 1,
            DownloadRate = 1024,
            IsSeed = true,
        };
        using var dialog = Create(frame, peers: [seed]);

        var cells = Enumerable.Range(0, 7).Select(column => dialog.PeerList.GetItemText(0, column));
        cells.Should().Equal("[2001:db8::1]:6881", "Unknown", "Incoming", "100%", "1 KB/s", "0 KB/s", "Yes");
        _service.PeerReads.Should().BeEmpty("nothing reloads them until the user asks");
    });

    [Fact]
    public Task F5OnThePeersTab_ReloadsThePeers_AndSaysHowMany() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame, peers: Peers(2));
        _service.PeerList = Peers(12);
        dialog.Pages.SelectedIndex = DetailsDialog.PeersPage;

        var refresh = dialog.HandleKey(KeyCode.F5, KeyModifiers.None);

        refresh.Should().NotBeNull();
        await refresh!;
        _service.PeerReads.Should().Equal(Id);
        dialog.PeerList.ItemCount.Should().Be(12);
        dialog.PeerList.GetItemText(11).Should().Be("203.0.113.12:6881");
        dialog.Announcer.LastMessage.Should().Be("Refreshed, 12 peers");

        _service.PeerList = Peers(1);
        await dialog.HandleKey(KeyCode.F5, KeyModifiers.None)!;
        dialog.PeerList.ItemCount.Should().Be(1);
        dialog.Announcer.LastMessage.Should().Be("Refreshed, 1 peer");
    });

    [Fact]
    public Task F5OnAnotherTab_OrAnotherKey_IsLeftToWxWidgets() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        dialog.HandleKey(KeyCode.F5, KeyModifiers.None).Should().BeNull("the General tab has nothing to reload");
        dialog.Pages.SelectedIndex = DetailsDialog.PeersPage;
        dialog.HandleKey(KeyCode.F5, KeyModifiers.Control).Should().BeNull();
        dialog.HandleKey(KeyCode.Escape, KeyModifiers.None).Should().BeNull("Escape still closes the dialog");
        _service.PeerReads.Should().BeEmpty();
    });

    [Fact]
    public Task TheRefreshButton_ReloadsThePeers() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);
        _service.PeerList = Peers(3);

        // Through wxWidgets' own handling of a click.
        WindowMessages.ClickButton(dialog.RefreshButton.Parent!.NativeHandle, dialog.RefreshButton.Id,
            dialog.RefreshButton.NativeHandle);

        _service.PeerReads.Should().Equal(Id);
        dialog.PeerList.ItemCount.Should().Be(3);
        dialog.Announcer.LastMessage.Should().Be("Refreshed, 3 peers");
    });

    [Fact]
    public Task AReload_KeepsTheFocusOnTheSamePeer() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame, peers: [Peer("a:1"), Peer("b:1"), Peer("c:1")]);
        dialog.PeerList.FocusedItem = 1;
        dialog.PeerList.Select(1);

        // b moved down a row, and its numbers changed.
        _service.PeerList = [Peer("0:1"), Peer("a:1"), Peer("b:1", down: 4096), Peer("c:1")];
        await dialog.RefreshPeersAsync();

        dialog.PeerList.FocusedItem.Should().Be(2);
        dialog.PeerList.IsSelected(2).Should().BeTrue();
        dialog.PeerList.SelectedItemCount.Should().Be(1);
        dialog.PeerList.GetItemText(2, 4).Should().Be("4 KB/s");

        // b left: the focus stays on its row.
        _service.PeerList = [Peer("0:1"), Peer("a:1"), Peer("c:1")];
        await dialog.RefreshPeersAsync();

        dialog.PeerList.FocusedItem.Should().Be(2);
        dialog.PeerList.GetItemText(2).Should().Be("c:1");
        dialog.PeerList.SelectedItemCount.Should().Be(0);

        // Every peer left.
        _service.PeerList = [];
        await dialog.RefreshPeersAsync();
        dialog.PeerList.ItemCount.Should().Be(0);
        dialog.Announcer.LastMessage.Should().Be("Refreshed, 0 peers");
    });

    [Fact]
    public Task AReloadThatFails_SaysSo_AndKeepsThePeers() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame, peers: Peers(2));
        _service.OnGetPeers = static _ => throw new InvalidOperationException("The engine is gone.");

        await dialog.RefreshPeersAsync();

        dialog.PeerList.ItemCount.Should().Be(2);
        dialog.Announcer.LastMessage.Should().Be("Can't reload the peers.");
    });

    [Fact]
    public Task Escape_PressesClose() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        // wxWidgets turns Escape into a click on the button with the escape id, which closes the dialog with it.
        dialog.EscapeId.Should().Be(StandardId.Close);
        dialog.AffirmativeId.Should().Be(StandardId.Close);
        dialog.FindWindow(StandardId.Close).Should().BeSameAs(dialog.CloseButton);
        dialog.CloseButton.IsEnabled.Should().BeTrue();
        dialog.FindWindow(StandardId.Cancel).Should().BeNull("Close is the only way out");
        AccessibilityInfo.Of(dialog.CloseButton).Name.Should().Be("Close");
    });
}
