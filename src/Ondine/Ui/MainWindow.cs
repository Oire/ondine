using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using WxKit;
using static WxKit.Gettext;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>
/// Ondine's main window: the torrent list, the menus and the status bar. <see cref="MainWindowHost"/> owns it,
/// so it can be rebuilt (for a language change) without anything else keeping a reference to it.
/// </summary>
/// <remarks>
/// The engine, the kill switch and the metered-network watch raise their events on thread-pool threads, so every
/// handler here goes through <see cref="Application.Post"/>. <see cref="Dispose"/>, and closing the window,
/// remove every handler it added and stop its timer: wxKit 0.1.1 windows have no destroy hook of their own.
/// </remarks>
internal sealed class MainWindow: Frame, IDisposable {
    /// <summary>The size the window first opens at, in device-independent pixels.</summary>
    private static readonly Size InitialSize = new(900, 500);

    /// <summary>Where View sits on the menu bar: after File and Torrent.</summary>
    private const int ViewMenuPosition = 2;

    private readonly ITorrentService _torrents;
    private readonly IKillSwitchState _killSwitch;
    private readonly IMeteredState _metered;
    private readonly SettingsService _settings;
    private readonly Panel _panel;
    private readonly StaticText _listLabel;
    private readonly Dictionary<ListFilter, MenuItem> _filterItems = [];
    private readonly Dictionary<ColumnId, MenuItem> _sortItems = [];
    private readonly List<(string Name, List<MenuItem> Items)> _menuLevels = [];
    private MenuItem? _addedOrderItem;
    private MenuItem? _ascendingItem;
    private MenuItem? _descendingItem;
    private string[] _statusFields = [];
    private bool _released;

    public MainWindow(ITorrentService torrents, IKillSwitchState killSwitch, IMeteredState metered,
        SettingsService settings) : base(null, App.Name) {
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        _metered = metered ?? throw new ArgumentNullException(nameof(metered));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        var view = settings.Current.View;

        // A panel gives the frame its standard background and keyboard navigation.
        _panel = new Panel(this);

        // Made before the label, so the label stays the one just before the list.
        Announcer = new Announcer(new LiveRegion(_panel));
        _listLabel = new StaticText(_panel, ListName(view.Filter));
        TorrentList = new TorrentListView(
            _panel,
            _torrents.GetSnapshot,
            view.Columns,
            new TorrentListModel(view.SortBy, view.SortDirection, view.Filter)
        );

        var gap = FromDip(8);
        var sizer = new BoxSizer(Orientation.Vertical);
        sizer.Add(_listLabel, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, gap));
        sizer.Add(TorrentList, new SizerFlags(1).Expand().Border(Direction.All, gap));
        _panel.Sizer = sizer;

        var statusBar = CreateStatusBar(StatusBarText.FieldCount);
        statusBar?.SetStatusWidths([-2, -3, -4]);
        MenuBar = BuildMenuBar();

        TorrentList.ColumnClick += (_, e) => SortByColumnAt(e.Column);
        TorrentList.Refreshed += (_, _) => UpdateStatusBar();
        Closing += (_, e) => {
            Release();
            e.Skip();
        };

        _torrents.TorrentAdded += OnTorrentEvent;
        _torrents.TorrentFinished += OnTorrentEvent;
        _torrents.TorrentFailed += OnTorrentEvent;
        _killSwitch.StateChanged += OnNetworkChanged;
        _metered.Changed += OnNetworkChanged;

        TorrentList.RefreshNow();
        TorrentList.Sort(view.SortBy, view.SortDirection);
        if (TorrentList.FocusedTorrent is null && TorrentList.Model.Rows.Count > 0) {
            TorrentList.FocusTorrent(TorrentList.Model.Rows[0].Id);
        }

        UpdateListName();
        TorrentList.StartUpdating();

        Size = FromDip(InitialSize);
        Center();
        TorrentList.SetFocus();
    }

    /// <summary>The torrent list.</summary>
    internal TorrentListView TorrentList { get; }

    /// <summary>What the window tells screen readers about the user's own actions.</summary>
    internal Announcer Announcer { get; }

    /// <summary>The label before the list, which names it too.</summary>
    internal string ListLabel => _listLabel.Label;

    /// <summary>The status bar's fields, as last shown.</summary>
    internal IReadOnlyList<string> StatusFields => _statusFields;

    /// <summary>
    /// Every level of the menus, read back from wxWidgets: the menu bar's titles, then each menu and submenu.
    /// </summary>
    internal IReadOnlyList<MenuLevel> MenuLevels {
        get {
            var bar = MenuBar ?? throw new InvalidOperationException("The window has no menu bar.");
            List<MenuLevel> levels = [
                new("Menu bar", [.. Enumerable.Range(0, bar.MenuCount).Select(bar.GetMenuLabel)]),
            ];
            levels.AddRange(_menuLevels.Select(static level =>
                new MenuLevel(level.Name, [.. level.Items.Select(static item => item.Label)])));
            return levels;
        }
    }

    /// <summary>Shows a modal dialog and returns the id of the button that closed it; tests replace it.</summary>
    internal Func<Dialog, int> ShowModalDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>
    /// Shows the window, restores it if it's minimized and brings it to the front, as when another copy of Ondine
    /// was started.
    /// </summary>
    public void BringToFront() {
        if (IsIconized) {
            Restore();
        }

        Show();
        Raise();
    }

    /// <summary>
    /// Removes every handler the window added to the engine, the kill switch and the metered-network watch, stops
    /// its timer and destroys it.
    /// </summary>
    public void Dispose() {
        Release();
        if (!IsDestroyed && !IsBeingDeleted) {
            Destroy();
        }
    }

    /// <summary>Shows only the torrents <paramref name="filter"/> lets through, saves it and announces it.</summary>
    internal void SetFilter(ListFilter filter) {
        TorrentList.SetFilter(filter);
        _filterItems[filter].Checked = true;
        SaveView(view => view with { Filter = filter });
        UpdateListName();
        UpdateStatusBar();

        var shown = TorrentList.Model.Rows.Count;
        Announcer.Announce(
            _n("Showing {0}, {1} torrent", "Showing {0}, {1} torrents", shown, Formatting.FilterName(filter), shown),
            AnnouncementPriority.Medium
        );
    }

    /// <summary>Sorts the list, saves the choice and announces it: "Sorted by Size, descending".</summary>
    internal void SetSort(ColumnId? column, SortDirection direction) {
        TorrentList.Sort(column, direction);
        CheckSortItems();
        SaveView(view => view with { SortBy = column, SortDirection = direction });

        var message = (column, direction) switch {
            (null, SortDirection.Ascending) => _("Sorted in the order added"),
            (null, _) => _("Sorted in the order added, newest first"),
            (ColumnId by, SortDirection.Ascending) => _("Sorted by {0}, ascending", Columns.Heading(by)),
            (ColumnId by, _) => _("Sorted by {0}, descending", Columns.Heading(by)),
        };
        Announcer.Announce(message, AnnouncementPriority.Medium);
    }

    /// <summary>
    /// Sorts by the saved column again, without a word: once the last session's torrents are restored, which
    /// the list took in the order they came.
    /// </summary>
    internal void SortAsSaved() {
        if (IsAlive) {
            TorrentList.Sort(TorrentList.Model.SortBy, TorrentList.Model.Direction);
        }
    }

    /// <summary>Opens the Columns dialog; OK saves the columns and rebuilds the list's.</summary>
    internal void ChooseColumns() {
        using var dialog = new ColumnsDialog(this, TorrentList.VisibleColumns);
        if (ShowModalDialog(dialog) == StandardId.Ok) {
            ApplyColumns(dialog.VisibleColumns);
        }
    }

    /// <summary>
    /// Shows <paramref name="columns"/>, saves them, and rebuilds the Sort by menu. Hiding the column the list is
    /// sorted by puts it back in the order the torrents were added.
    /// </summary>
    internal void ApplyColumns(IEnumerable<ColumnId> columns) {
        var arranged = Columns.Arrange(columns);
        var sortBy = TorrentList.Model.SortBy is { } by && arranged.Contains(by) ? by : (ColumnId?)null;

        if (sortBy != TorrentList.Model.SortBy) {
            TorrentList.Sort(sortBy, TorrentList.Model.Direction);
        }

        TorrentList.SetColumns(arranged);
        SaveView(view => view with { Columns = arranged, SortBy = sortBy });
        RebuildViewMenu();
    }

    /// <summary>Help, then About: the native About box.</summary>
    internal void ShowAbout() {
        var about = AboutInfo.For(typeof(MainWindow).Assembly);

        // The license line goes with the description: a license of its own would be a collapsed pane.
        var info = new AboutDialogInfo {
            Name = about.Name,
            Version = about.Version,
            Description = $"{about.Description}\n{about.License}",
            Copyright = about.Copyright,
            WebSite = about.WebSite,
        };
        AboutBox.Show(info, this);
    }

    private static string ListName(ListFilter filter) => filter == ListFilter.All
        ? _("Torrents")
        : _("Torrents: {0}", Formatting.FilterName(filter));

    // Raised on a thread-pool thread.
    private void OnTorrentEvent(object? sender, TorrentInfo torrent) => PostIfAlive(TorrentList.RefreshNow);

    // Raised on a thread-pool thread.
    private void OnNetworkChanged(object? sender, EventArgs e) => PostIfAlive(UpdateStatusBar);

    private bool IsAlive => !_released && !IsDestroyed;

    /// <summary>
    /// Runs <paramref name="action"/> on the GUI thread, unless the window is gone by then. Called from any
    /// thread; once the event loop has ended there's nothing to update, and the event is dropped.
    /// </summary>
    private void PostIfAlive(Action action) {
        try {
            Application.Post(() => {
                if (IsAlive) {
                    action();
                }
            });
        } catch (InvalidOperationException) {
            // No application is running any more.
        }
    }

    /// <summary>Removes the handlers and stops the timer, once.</summary>
    private void Release() {
        if (_released) {
            return;
        }

        _released = true;
        _torrents.TorrentAdded -= OnTorrentEvent;
        _torrents.TorrentFinished -= OnTorrentEvent;
        _torrents.TorrentFailed -= OnTorrentEvent;
        _killSwitch.StateChanged -= OnNetworkChanged;
        _metered.Changed -= OnNetworkChanged;
        TorrentList.Dispose();
    }

    private void UpdateListName() {
        var name = ListName(TorrentList.Model.Filter);
        if (_listLabel.Label != name) {
            _listLabel.SetLabel(name);
            _panel.Layout();
        }

        TorrentList.SetAccessibleName(name);
    }

    private void UpdateStatusBar() {
        if (StatusBar is null) {
            return;
        }

        var fields = StatusBarText.Fields(
            TorrentList.Model.All,
            TorrentList.Model.Rows.Count,
            TorrentList.Model.Filter,
            _killSwitch.State,
            _killSwitch.Reason,
            _metered.IsMetered
        );

        for (var index = 0; index < fields.Count; index++) {
            if (index >= _statusFields.Length || _statusFields[index] != fields[index]) {
                SetStatusText(fields[index], index);
            }
        }

        _statusFields = [.. fields];
    }

    /// <summary>
    /// A click on the heading of the column at <paramref name="index"/>: sorts by it, ascending, or turns the sort
    /// around when it's already sorted by it.
    /// </summary>
    internal void SortByColumnAt(int index) {
        if (index < 0 || index >= TorrentList.VisibleColumns.Count) {
            return;
        }

        var column = TorrentList.VisibleColumns[index];

        // A second click on the same column turns the sort around.
        var direction = TorrentList.Model.SortBy == column && TorrentList.Model.Direction == SortDirection.Ascending
            ? SortDirection.Descending
            : SortDirection.Ascending;
        SetSort(column, direction);
    }

    private void SaveView(Func<ViewSettings, ViewSettings> change) {
        var current = _settings.Current;
        _settings.Update(current with { View = change(current.View) });
    }

    private MenuBar BuildMenuBar() {
        _menuLevels.Clear();
        var bar = new MenuBar();

        var file = new Menu();
        var fileItems = Level("File");
        // Opening a file arrives with Task 12, Settings with Task 16.
        // TRANSLATORS: In menus, keep the tab and the shortcut after it, which the menu shows and the keyboard
        // uses. The mnemonics (the letters after &) on each menu must differ from each other.
        var open = _("&Open torrent file...\tCtrl+O");
        AddItem(fileItems, file, open, action: null, enabled: false);
        AddItem(fileItems, file, _("&Settings...\tCtrl+,"), action: null, enabled: false);
        file.AppendSeparator();
        AddItem(fileItems, file, _("E&xit\tCtrl+Q"), () => Close());
        bar.Append(file, _("&File"));

        // The Torrent menu's items are wired with Tasks 13 and 14. Details has no shortcut, so Enter isn't taken
        // from the whole window: the list's own Enter opens it.
        var torrent = new Menu();
        var torrentItems = Level("Torrent");
        AddItem(torrentItems, torrent, _("&Pause or resume\tCtrl+P"), action: null, enabled: false);
        AddItem(torrentItems, torrent, _("&Remove...\tDelete"), action: null, enabled: false);
        AddItem(torrentItems, torrent, _("&Details..."), action: null, enabled: false);
        AddItem(torrentItems, torrent, _("Open download &folder\tCtrl+E"), action: null, enabled: false);
        torrent.AppendSeparator();
        AddItem(torrentItems, torrent, _("P&ause all"), action: null, enabled: false);
        AddItem(torrentItems, torrent, _("Resu&me all"), action: null, enabled: false);
        bar.Append(torrent, _("&Torrent"));

        bar.Append(BuildViewMenu(), _("&View"));

        var help = new Menu();
        var helpItems = Level("Help");
        // The manual arrives with Task 21, updates with Task 20.
        AddItem(helpItems, help, _("User &manual\tF1"), action: null, enabled: false);
        AddItem(helpItems, help, _("Check for &updates..."), action: null, enabled: false);
        help.AppendSeparator();
        AddItem(helpItems, help, _("&About Ondine\tShift+F1"), ShowAbout);
        bar.Append(help, _("&Help"));

        return bar;
    }

    /// <summary>The View menu: Show, Sort by and Columns.</summary>
    private Menu BuildViewMenu() {
        var view = new Menu();
        var viewItems = Level("View");

        var show = new Menu();
        var showItems = Level("View, Show");
        _filterItems.Clear();
        foreach (var (filter, label) in new[] {
            (ListFilter.All, _("&All")),
            (ListFilter.Downloading, _("&Downloading")),
            (ListFilter.Seeding, _("&Seeding")),
            (ListFilter.Paused, _("&Paused")),
            (ListFilter.WithErrors, _("With &errors")),
        }) {
            _filterItems[filter] = AddItem(showItems, show, label, () => SetFilter(filter), kind: MenuItemKind.Radio);
        }

        _filterItems[TorrentList.Model.Filter].Checked = true;
        viewItems.Add(view.AppendSubMenu(show, _("&Show")));

        var sort = new Menu();
        var sortItems = Level("View, Sort by");
        _sortItems.Clear();
        _addedOrderItem = AddItem(sortItems, sort, _("Added &order"), () => SetSort(null, TorrentList.Model.Direction),
            kind: MenuItemKind.Radio);
        foreach (var column in TorrentList.VisibleColumns) {
            _sortItems[column] = AddItem(sortItems, sort, Columns.MenuLabel(column),
                () => SetSort(column, TorrentList.Model.Direction), kind: MenuItemKind.Radio);
        }

        sort.AppendSeparator();
        _ascendingItem = AddItem(sortItems, sort, _("&Ascending"),
            () => SetSort(TorrentList.Model.SortBy, SortDirection.Ascending), kind: MenuItemKind.Radio);
        _descendingItem = AddItem(sortItems, sort, _("Des&cending"),
            () => SetSort(TorrentList.Model.SortBy, SortDirection.Descending), kind: MenuItemKind.Radio);
        viewItems.Add(view.AppendSubMenu(sort, _("Sort &by")));
        CheckSortItems();

        AddItem(viewItems, view, _("&Columns..."), ChooseColumns);
        return view;
    }

    /// <summary>Puts a new View menu in place of the old one, after the columns changed.</summary>
    private void RebuildViewMenu() {
        var bar = MenuBar;
        if (bar is null) {
            return;
        }

        _menuLevels.RemoveAll(static level => level.Name.StartsWith("View", StringComparison.Ordinal));

        // wxKit 0.1.1 has no way to free the menu this hands back, so it stays allocated; it's small, and
        // replaced only when the user changes the columns.
        bar.Replace(ViewMenuPosition, BuildViewMenu(), _("&View"));
    }

    private void CheckSortItems() {
        if (TorrentList.Model.SortBy is { } column && _sortItems.TryGetValue(column, out var item)) {
            item.Checked = true;
        } else if (_addedOrderItem is not null) {
            _addedOrderItem.Checked = true;
        }

        var directionItem = TorrentList.Model.Direction == SortDirection.Descending ? _descendingItem : _ascendingItem;
        if (directionItem is not null) {
            directionItem.Checked = true;
        }
    }

    private List<MenuItem> Level(string name) {
        List<MenuItem> items = [];
        _menuLevels.Add((name, items));
        return items;
    }

    private static MenuItem AddItem(List<MenuItem> level, Menu menu, string label, Action? action, bool enabled = true,
        MenuItemKind kind = MenuItemKind.Normal) {
        var item = menu.Append(StandardId.Any, label, kind: kind);
        if (action is not null) {
            item.Click += (_, _) => action();
        }

        if (!enabled) {
            item.Enabled = false;
        }

        level.Add(item);
        return item;
    }
}
