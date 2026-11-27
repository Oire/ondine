using Oire.Ondine.Engine;
using Serilog;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// The details of one torrent, on three tabs: General (read-only fields), Files and Peers. The peers don't
/// reload by themselves, so the list never changes under the user: F5 on the Peers tab, or the Refresh button,
/// reloads them and says how many there are. Close, or Escape, closes it.
/// </summary>
internal sealed class DetailsDialog: Dialog {
    /// <summary>How many rows a list shows without scrolling, at most.</summary>
    private const int VisibleRows = 10;

    /// <summary>How many columns the Peers list has.</summary>
    private const int PeerColumnCount = 7;

    /// <summary>The row of the General tab's form that holds the trackers, the one that grows.</summary>
    private const int TrackersRow = 6;

    /// <summary>The index of the Peers tab.</summary>
    internal const int PeersPage = 2;

    private static readonly ILogger Logger = Log.ForContext<DetailsDialog>();

    private readonly ITorrentService _torrents;
    private readonly TorrentDetails _details;
    private readonly string[] _fileHeadings;
    private readonly string[] _peerHeadings;
    private IReadOnlyList<PeerDetails> _peers = [];
    private bool _refreshing;

    /// <param name="parent">The main window.</param>
    /// <param name="torrents">Where the peers are reloaded from.</param>
    /// <param name="details">The torrent's details, read just before.</param>
    /// <param name="peers">Its peers, read just before.</param>
    public DetailsDialog(Window parent, ITorrentService torrents, TorrentDetails details,
        IReadOnlyList<PeerDetails> peers)
        : base(parent, TitleFor(details), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _details = details;
        ArgumentNullException.ThrowIfNull(peers);

        // Made first, so it isn't the label before any control.
        Announcer = new Announcer(new LiveRegion(this));

        var gap = FromDip(8);
        Pages = new Notebook(this);

        // General: one read-only field per fact, each with its label just before it.
        var general = new Panel(Pages);
        var form = new FlexGridSizer(2, gap, gap);
        NameField = AddField(general, form, _("&Name:"), TitleFor(details));
        FolderField = AddField(general, form, _("Fol&der:"), details.SavePath);
        SizeField = AddField(general, form, _("&Size:"), details.HasMetadata
            ? Formatting.Size(details.Size)
            : _("Unknown"));
        AddedField = AddField(general, form, _("&Added:"), Formatting.Date(details.Added));
        InfoHashField = AddField(general, form, _("Info &hash:"), details.InfoHash);
        CommentField = AddField(general, form, _("&Comment:"), OneLine(details.Comment));
        TrackersField = AddField(general, form, _("&Trackers:"), TrackerLines(details.Trackers), multiLine: true);
        form.AddGrowableColumn(1, 1);
        form.AddGrowableRow(TrackersRow, 1);
        general.Sizer = Bordered(form, gap);
        Pages.AddPage(general, _("General"));

        // Files: the full path of each, sorted by path.
        var filesPage = new Panel(Pages);
        var filesLabel = new StaticText(filesPage, _("&Files:"));
        FileList = new ListView(filesPage, style: ListCtrlStyle.Report);

        // Screen readers don't take a list's name from the label before it.
        FileList.SetAccessibleName(_("Files"));
        _fileHeadings = [_("File"), _("Size"), _("Progress")];
        AddColumns(FileList, _fileHeadings, rightAligned: [1, 2]);
        for (var row = 0; row < details.Files.Count; row++) {
            var cells = FileCells(details.Files[row]);
            FileList.InsertItem(row, cells[0]);
            for (var column = 1; column < cells.Length; column++) {
                FileList.SetItem(row, column, cells[column]);
            }
        }

        FitList(FileList, _fileHeadings, details.Files.Select(FileCells), narrow: true);
        if (FileList.ItemCount > 0) {
            FileList.Focus(0);
        }

        filesPage.Sizer = ListPage(filesLabel, FileList, null, gap);
        Pages.AddPage(filesPage, _("Files"));

        // Peers: reloaded only when the user asks.
        var peersPage = new Panel(Pages);
        var peersLabel = new StaticText(peersPage, _("&Peers:"));
        PeerList = new ListView(peersPage, style: ListCtrlStyle.Report);
        PeerList.SetAccessibleName(_("Peers"));
        _peerHeadings = [
            _("Address"), _("Client"), _("Direction"), _("Progress"), _("Download speed"), _("Upload speed"), _("Seed"),
        ];
        AddColumns(PeerList, _peerHeadings, rightAligned: [3, 4, 5]);
        RefreshButton = new Button(peersPage, _("&Refresh"));
        RefreshButton.Click += async (_, _) => await RefreshPeersAsync().ConfigureAwait(true);
        ShowPeers(peers);
        FitList(PeerList, _peerHeadings, [SamplePeerCells(), .. peers.Select(PeerCells)], narrow: true);
        peersPage.Sizer = ListPage(peersLabel, PeerList, RefreshButton, gap);
        Pages.AddPage(peersPage, _("Peers"));

        // Close, which Escape presses too, is the only button; wxWidgets names it in the interface language, with
        // no mnemonic on Windows.
        var buttons = new StdDialogButtonSizer();
        CloseButton = new Button(this, id: StandardId.Close);
        buttons.AddButton(CloseButton);
        buttons.Realize();
        CloseButton.SetDefault();
        AffirmativeId = StandardId.Close;
        EscapeId = StandardId.Close;

        // F5 has no button or menu of its own to carry it, so the dialog takes it as a key.
        CharHook += async (_, e) => {
            if (HandleKey(e.KeyCode, e.Modifiers) is not { } refresh) {
                e.Skip();
                return;
            }

            await refresh.ConfigureAwait(true);
        };

        var sizer = new BoxSizer(Orientation.Vertical);
        sizer.Add(Pages, new SizerFlags(1).Expand().Border(Direction.All, gap));
        sizer.Add(buttons, SizerFlags.Default.Expand().Border(Direction.Left | Direction.Right | Direction.Bottom, gap));
        Sizer = sizer;
        Fit();
        MinSize = Size;
        CenterOnParent();
        NameField.SetFocus();
    }

    /// <summary>The three tabs: General, Files and Peers.</summary>
    internal Notebook Pages { get; }

    internal TextCtrl NameField { get; }

    internal TextCtrl FolderField { get; }

    internal TextCtrl SizeField { get; }

    internal TextCtrl AddedField { get; }

    internal TextCtrl InfoHashField { get; }

    internal TextCtrl CommentField { get; }

    /// <summary>Every tracker and how it's doing, one per line.</summary>
    internal TextCtrl TrackersField { get; }

    internal ListView FileList { get; }

    internal ListView PeerList { get; }

    internal Button RefreshButton { get; }

    internal Button CloseButton { get; }

    /// <summary>What the dialog tells screen readers after a reload.</summary>
    internal Announcer Announcer { get; }

    /// <summary>The peers the list shows, in its order.</summary>
    internal IReadOnlyList<PeerDetails> Peers => _peers;

    /// <summary>The dialog's title: the torrent's name, or "Name not known yet" for a magnet link without one.</summary>
    public static string TitleFor(TorrentDetails details) {
        ArgumentNullException.ThrowIfNull(details);
        return details.Name.Length > 0 ? details.Name : _("Name not known yet");
    }

    /// <summary>Whether a key is the reload key, F5, with no modifier.</summary>
    internal static bool IsRefreshKey(KeyCode key, KeyModifiers modifiers) =>
        key == KeyCode.F5 && modifiers == KeyModifiers.None;

    /// <summary>
    /// A key pressed anywhere in the dialog: F5 on the Peers tab reloads the peers, and gives back the reload to
    /// wait for. Any other key, or F5 on another tab, gives null and goes on to wxWidgets, so Escape still closes.
    /// </summary>
    internal Task? HandleKey(KeyCode key, KeyModifiers modifiers) =>
        IsRefreshKey(key, modifiers) && Pages.Selection == PeersPage ? RefreshPeersAsync() : null;

    /// <summary>
    /// Reloads the peers and says how many there are: "Refreshed, 12 peers". The focus and the selection stay on
    /// the same peers, by address, while they're still connected.
    /// </summary>
    internal async Task RefreshPeersAsync() {
        if (_refreshing) {
            return;
        }

        _refreshing = true;
        try {
            IReadOnlyList<PeerDetails> peers;
            try {
                peers = await _torrents.GetPeersAsync(_details.Id).ConfigureAwait(true);
            } catch (Exception ex) when (ex is not OperationCanceledException) {
                Logger.Error(ex, "Reloading the peers of torrent {Id} failed", _details.Id);
                if (!IsDestroyed) {
                    Announcer.Announce(_("Can't reload the peers."), AnnouncementPriority.Medium);
                }

                return;
            }

            if (IsDestroyed) {
                return;
            }

            ShowPeers(peers);
            FitList(PeerList, _peerHeadings, peers.Select(PeerCells), narrow: false);
            Announcer.Announce(
                _n("Refreshed, {0} peer", "Refreshed, {0} peers", peers.Count, peers.Count),
                AnnouncementPriority.Medium
            );
        } finally {
            _refreshing = false;
        }
    }

    /// <summary>The cells of a file's row: its path, size and progress, or "Skipped" for one not downloaded.</summary>
    internal static string[] FileCells(FileDetails file) => [
        file.Path,
        Formatting.Size(file.Size),
        file.IsSkipped ? _("Skipped") : Formatting.Percent(file.Progress),
    ];

    /// <summary>The cells of a peer's row, in the order of the columns.</summary>
    internal static string[] PeerCells(PeerDetails peer) => [
        peer.Address,
        peer.Client.Length > 0 ? peer.Client : _("Unknown"),
        Formatting.Direction(peer.Direction),
        Formatting.Percent(peer.Progress),
        Formatting.Speed(peer.DownloadRate),
        Formatting.Speed(peer.UploadRate),
        Formatting.YesNo(peer.IsSeed),
    ];

    /// <summary>The trackers, one per line with its status, or "No trackers".</summary>
    internal static string TrackerLines(IReadOnlyList<TrackerDetails> trackers) => trackers.Count == 0
        ? _("No trackers")
        : String.Join(Environment.NewLine, trackers.Select(Formatting.Tracker));

    /// <summary>
    /// Shows <paramref name="peers"/>, changing only the cells that differ, and keeps the focus and the selection
    /// on the same peers; the focus moves only when its peer moved or left, so a screen reader isn't told of a focus
    /// that didn't move.
    /// </summary>
    private void ShowPeers(IReadOnlyList<PeerDetails> peers) {
        var focusedIndex = (int)PeerList.FocusedItem;
        var focused = focusedIndex >= 0 && focusedIndex < _peers.Count ? _peers[focusedIndex].Address : null;
        HashSet<string> selected = [];
        for (var index = PeerList.FirstSelected; index >= 0; index = PeerList.GetNextSelected(index)) {
            if (index < _peers.Count) {
                selected.Add(_peers[(int)index].Address);
            }
        }

        _peers = peers;
        while (PeerList.ItemCount > peers.Count) {
            PeerList.DeleteItem(PeerList.ItemCount - 1);
        }

        for (var row = 0; row < peers.Count; row++) {
            var cells = PeerCells(peers[row]);
            if (row >= PeerList.ItemCount) {
                PeerList.InsertItem(row, cells[0]);
            }

            for (var column = 0; column < PeerColumnCount; column++) {
                if (PeerList.GetItemText(row, column) != cells[column]) {
                    PeerList.SetItem(row, column, cells[column]);
                }
            }

            var wanted = selected.Contains(peers[row].Address);
            if (PeerList.IsSelected(row) != wanted) {
                PeerList.Select(row, wanted);
            }
        }

        if (peers.Count == 0) {
            return;
        }

        // The same peer where it is now; when it left, the row it was on, or the last.
        var target = focused is null ? -1 : peers.ToList().FindIndex(peer => peer.Address == focused);
        if (target < 0 && focusedIndex >= 0) {
            target = Math.Min(focusedIndex, peers.Count - 1);
        }

        if (target < 0) {
            target = 0;
        }

        if (PeerList.FocusedItem != target) {
            PeerList.Focus(target);
        }
    }

    /// <summary>A label and a read-only field after it, in the form's two columns.</summary>
    private static TextCtrl AddField(Window page, FlexGridSizer form, string label, string value,
        bool multiLine = false) {
        var text = new StaticText(page, label);
        var style = TextCtrlStyle.ReadOnly | (multiLine ? TextCtrlStyle.MultiLine | TextCtrlStyle.DontWrap : TextCtrlStyle.None);
        var field = new TextCtrl(page, value, style: style);
        var width = page.GetTextExtent(new string('x', 60)).Width;
        field.MinSize = new Size(width, multiLine ? page.GetTextExtent("x").Height * 6 : -1);
        form.Add(text, multiLine ? SizerFlags.Default : SizerFlags.Default.CenterVertical());
        form.Add(field, new SizerFlags(1).Expand());
        return field;
    }

    /// <summary>A page holding a list's label, the list, and a button under it when there's one.</summary>
    private static BoxSizer ListPage(StaticText label, ListView list, Button? button, int gap) {
        var sizer = new BoxSizer(Orientation.Vertical);
        sizer.Add(label, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, gap));
        sizer.Add(list, new SizerFlags(1).Expand().Border(Direction.All, gap));
        if (button is not null) {
            sizer.Add(button, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Bottom, gap));
        }

        return sizer;
    }

    private static BoxSizer Bordered(Sizer contents, int gap) {
        var border = new BoxSizer(Orientation.Vertical);
        border.Add(contents, new SizerFlags(1).Expand().Border(Direction.All, gap));
        return border;
    }

    /// <summary>The columns of a list, each as wide as its heading until <see cref="FitList"/> fits it.</summary>
    private static void AddColumns(ListView list, string[] headings, int[] rightAligned) {
        for (var column = 0; column < headings.Length; column++) {
            var format = rightAligned.Contains(column) ? ListColumnFormat.Right : ListColumnFormat.Left;
            list.AppendColumn(headings[column], format, Columns.FitHeading);
        }
    }

    /// <summary>
    /// Sizes each column to fit its heading and its widest cell (a path only up to about 80 characters): exactly
    /// with <paramref name="narrow"/>, else only wider, so a reload never narrows a column under the user. Makes
    /// the list tall enough for up to ten rows, measured from the rows themselves, so it scales with the DPI.
    /// </summary>
    /// <remarks>
    /// A column made with "fit the heading" while it's the last one fills the list's whole width, so the widths
    /// are set here once every column is there.
    /// </remarks>
    private void FitList(ListView list, string[] headings, IEnumerable<string[]> rows, bool narrow) {
        var padding = FromDip(16);
        var headingPadding = FromDip(24);
        var widest = GetTextExtent(new string('x', 80)).Width;
        var all = rows.ToList();
        for (var column = 0; column < headings.Length; column++) {
            var cells = all.Count == 0 ? 0 : all.Max(row => Math.Min(GetTextExtent(row[column]).Width, widest)) + padding;
            var needed = Math.Max(GetTextExtent(headings[column]).Width + headingPadding, cells);
            if (narrow ? needed != list.GetColumnWidth(column) : needed > list.GetColumnWidth(column)) {
                list.SetColumnWidth(column, needed);
            }
        }

        // wxWidgets asserts on the rectangle of a row that isn't there.
        var rowHeight = list.ItemCount > 0 && list.TryGetItemRect(0, out var row)
            ? row.Height
            : GetTextExtent("x").Height + FromDip(4);

        // One row more for the headings, and half a row to keep the last row clear of the edge.
        var visible = Math.Clamp(list.ItemCount, 4, VisibleRows) + 1;
        var width = Enumerable.Range(0, headings.Length).Sum(column => list.GetColumnWidth(column)) + FromDip(24);
        list.MinSize = new Size(width, (rowHeight * visible) + (rowHeight / 2));
    }

    /// <summary>A peer row with typical values, so the Peers list is wide enough before its first peer arrives.</summary>
    private static string[] SamplePeerCells() => PeerCells(new PeerDetails {
        Address = "[2001:db8:ffff:ffff::1]:65535",
        Client = "qBittorrent",
        Progress = 0.999,
        DownloadRate = 1000L * 1024 * 1024,
        UploadRate = 1000L * 1024 * 1024,
    });

    /// <summary>A comment on one line: a read-only single-line field would show only up to the first break.</summary>
    private static string OneLine(string text) =>
        String.Join(" ", text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
