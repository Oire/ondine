using System.Runtime.InteropServices;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui.SettingsPages;
using Oire.Ondine.Utils;
using Serilog;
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
/// remove every handler it added, stop its timer and free the context menu.
/// </remarks>
internal sealed class MainWindow: Frame, IDisposable {
    /// <summary>The size the window first opens at, in device-independent pixels.</summary>
    private static readonly Size InitialSize = new(900, 500);

    /// <summary>Where View sits on the menu bar: after File and Torrent.</summary>
    private const int ViewMenuPosition = 2;

    /// <summary>The Show box's filters, in its order and View, Show's.</summary>
    private static readonly ListFilter[] Filters = Enum.GetValues<ListFilter>();

    private static readonly ILogger Logger = Log.ForContext<MainWindow>();

    private readonly ITorrentService _torrents;
    private readonly IKillSwitchState _killSwitch;
    private readonly IMeteredState _metered;
    private readonly SettingsService _settings;
    private readonly TorrentAdder _adds;
    private readonly SettingsApplier? _applier;
    private readonly Func<IReadOnlyList<AdapterInfo>> _adapters;
    private readonly IUpdateService _updates;
    private readonly Panel _panel;
    private readonly StaticText _showLabel;
    private readonly StaticText _listLabel;
    private readonly Dictionary<ListFilter, MenuItem> _filterItems = [];
    private readonly Dictionary<ColumnId, MenuItem> _sortItems = [];
    private readonly List<(string Name, List<MenuItem> Items)> _menuLevels = [];
    private MenuItem? _addedOrderItem;
    private MenuItem? _ascendingItem;
    private MenuItem? _descendingItem;
    private readonly Menu _contextMenu;
    private string[] _statusFields = [];
    private bool _released;
    private bool _showingDetails;
    private bool _showingSettings;
    private bool _exiting;
    private bool _showingUpdate;
    private int _modalDepth;
    private bool _unreadableListPending;

    /// <param name="torrents">The torrent service.</param>
    /// <param name="killSwitch">The kill switch's state, for the status bar.</param>
    /// <param name="metered">Whether the network is metered, for the status bar.</param>
    /// <param name="settings">The settings, for the view and the download folder.</param>
    /// <param name="adds">
    /// Adds torrents; one is shared by every main window, so a rebuilt one doesn't add what Ondine was started
    /// with again. Null makes one of the window's own.
    /// </param>
    /// <param name="applier">
    /// Puts what the Settings dialog changes in force; null leaves its OK and Apply doing nothing.
    /// </param>
    /// <param name="adapters">The network adapters, for the VPN protection page of Settings.</param>
    /// <param name="updates">Checks for updates and installs them.</param>
    public MainWindow(ITorrentService torrents, IKillSwitchState killSwitch, IMeteredState metered,
        SettingsService settings, TorrentAdder? adds, SettingsApplier? applier,
        Func<IReadOnlyList<AdapterInfo>> adapters, IUpdateService updates) : base(null, App.Name) {
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        _metered = metered ?? throw new ArgumentNullException(nameof(metered));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _adds = adds ?? new TorrentAdder(torrents);
        _applier = applier;
        _adapters = adapters ?? throw new ArgumentNullException(nameof(adapters));
        _updates = updates ?? throw new ArgumentNullException(nameof(updates));
        var view = settings.Current.View;
        if (AppIcon.ForWindow() is { Count: > 0 } icons) {
            Icons = icons;
        }

        // A panel gives the frame its standard background and keyboard navigation.
        _panel = new Panel(this);

        // Made before the labels, so each label stays the one just before its control.
        Announcer = new Announcer(new LiveRegion(_panel));

        // The Show box and the Add button come before the list, in the tab order too.
        _showLabel = new StaticText(_panel, _("&Show:"));
        FilterChoice = new Choice(_panel, Filters.Select(Formatting.FilterName));
        FilterChoice.SelectedIndex = Array.IndexOf(Filters, view.Filter);
        FilterChoice.SelectionChanged += (_, _) => ChooseFilterAt(FilterChoice.SelectedIndex);
        AddButton = new Button(_panel, _("&Add torrent file..."));
        AddButton.Click += async (_, _) => await OpenTorrentFilesAsync().ConfigureAwait(true);

        _listLabel = new StaticText(_panel, ListName(view.Filter));
        TorrentList = new TorrentListView(
            _panel,
            _torrents.GetSnapshot,
            view.Columns,
            new TorrentListModel(view.SortBy, view.SortDirection, view.Filter)
        );

        var gap = FromDip(8);
        var bar = new BoxSizer(Orientation.Horizontal);
        bar.Add(_showLabel, SizerFlags.Default.CenterVertical().Border(Direction.Right, gap));
        bar.Add(FilterChoice, SizerFlags.Default.CenterVertical().Border(Direction.Right, gap * 2));
        bar.Add(AddButton, SizerFlags.Default.CenterVertical());

        var sizer = new BoxSizer(Orientation.Vertical);
        sizer.Add(bar, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, gap));
        sizer.Add(_listLabel, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, gap));
        sizer.Add(TorrentList, new SizerFlags(1).Expand().Border(Direction.All, gap));
        _panel.Sizer = sizer;

        var statusBar = CreateStatusBar(StatusBarText.FieldCount);
        statusBar?.SetStatusWidths([-2, -3, -4]);
        MenuBar = BuildMenuBar();

        // Built once and kept; no menu bar owns it, so Release frees it.
        _contextMenu = new Menu();
        AddTorrentItems(Level("Context menu"), _contextMenu);
        ShowPopupMenu = (menu, position) => TorrentList.PopupMenu(menu, position);

        TorrentList.ColumnClick += (_, e) => SortByColumnAt(e.Column);

        // Enter on the focused row and a double-click on a row; not Space, which only selects.
        TorrentList.RowOpened += async (_, _) => await ShowDetailsAsync().ConfigureAwait(true);

        // Right-click, the context menu key and Shift+F10 all raise it.
        TorrentList.ContextMenuRequested += (_, _) => ShowContextMenu();
        TorrentList.Refreshed += (_, _) => UpdateStatusBar();
        Closing += (_, e) => {
            // Close to tray: the close button and Alt+F4 hide the window; File, then Exit always exits.
            if (!_exiting && e.CanCancel && HideOnClose()) {
                e.Cancel = true;
                Hide();
                return;
            }

            Release();
            Exiting?.Invoke(this, EventArgs.Empty);
            e.Skip();
        };

        // Ctrl+V and Ctrl+Shift+P have no menu item, as Ctrl+V in SIC!: the window takes them as keys, wherever
        // the focus is.
        CharHook += async (_, e) => {
            if (IsPasteKey(e.KeyCode, e.Modifiers)) {
                await PasteFromClipboardAsync().ConfigureAwait(true);
            } else if (IsPauseOrResumeAllKey(e.KeyCode, e.Modifiers)) {
                await PauseOrResumeAllAsync().ConfigureAwait(true);
            } else {
                e.Skip();
            }
        };

        // Files dropped anywhere on the window; Windows hands a drop to the nearest window that accepts files.
        foreach (var target in new Window[] { this, _panel, TorrentList }) {
            target.AcceptsDroppedFiles = true;
            target.FilesDropped += async (_, e) => await AddDroppedFilesAsync(e.Files).ConfigureAwait(true);
        }

        _torrents.TorrentAdded += OnTorrentEvent;
        _torrents.TorrentFinished += OnTorrentEvent;
        _torrents.TorrentFailed += OnTorrentEvent;
        _killSwitch.StateChanged += OnNetworkChanged;
        _metered.Changed += OnNetworkChanged;

        // An update the quiet check found while the window was hidden in the tray is told of when it comes back.
        Activated += (_, e) => {
            if (e.IsActive) {
                TellPendingUpdate();
                TellUnreadableList();
            }

            e.Skip();
        };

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

    /// <summary>The Show box before the list: the same filters as View, then Show, kept in step with it.</summary>
    internal Choice FilterChoice { get; }

    /// <summary>The Add torrent file button, which does what File, then Open torrent file does.</summary>
    internal Button AddButton { get; }

    /// <summary>The label before the Show box, which names it.</summary>
    internal string ShowLabel => _showLabel.Label;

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
                new("Menu bar", [.. Enumerable.Range(0, bar.Menus.Count).Select(bar.GetMenuLabel)]),
            ];
            levels.AddRange(_menuLevels.Select(static level =>
                new MenuLevel(level.Name, [.. level.Items.Select(static item => item.Label)])));
            return levels;
        }
    }

    /// <summary>The items of one menu level, as <see cref="MenuLevels"/> names it ("Torrent", "Context menu").</summary>
    internal IReadOnlyList<MenuItem> MenuItemsOf(string level) =>
        _menuLevels.Single(entry => entry.Name == level).Items;

    /// <summary>Shows a modal dialog and returns the id of the button that closed it; tests replace it.</summary>
    internal Func<Dialog, int> ShowModalDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>
    /// The update the quiet check found while the window was hidden or busy, told of (never opened) when the user
    /// comes back to the window.
    /// </summary>
    internal UpdateInfo? PendingUpdate { get; private set; }

    /// <summary>
    /// Pops up a menu at a point in the list's client area, until the user closes it; tests replace it, since it
    /// waits for the user.
    /// </summary>
    internal Func<Menu, Point, bool> ShowPopupMenu { get; set; }

    /// <summary>Opens a folder in Explorer, false when Windows couldn't; tests replace it.</summary>
    internal Func<string, bool> OpenFolder { get; set; } = Desktop.Open;

    /// <summary>Opens the user manual in the default browser, false when Windows couldn't; tests replace it.</summary>
    internal Func<string, bool> OpenManual { get; set; } = Desktop.Open;

    /// <summary>The folder whose <c>help\</c> holds the user manual: ondine.exe's; tests replace it.</summary>
    internal string AppFolder { get; set; } = AppContext.BaseDirectory;

    /// <summary>The torrents the Torrent menu acts on: the selected ones, else the focused one, else none.</summary>
    internal IReadOnlyList<TorrentInfo> ChosenTorrents {
        get {
            var selected = TorrentList.SelectedTorrents;
            if (selected.Count > 0) {
                return selected;
            }

            return TorrentList.FocusedTorrent is { } focused ? [focused] : [];
        }
    }

    /// <summary>
    /// Torrent, then Pause or resume (Ctrl+P): resumes the chosen torrents when none of them runs, and pauses them
    /// all otherwise, then says so.
    /// </summary>
    internal async Task PauseOrResumeAsync() {
        var chosen = ChosenTorrents;
        if (chosen.Count == 0) {
            Announcer.Announce(TorrentActions.NothingSelected, AnnouncementPriority.Medium);
            return;
        }

        if (TorrentActions.Toggle(chosen) == ToggleAction.Pause) {
            await PauseAsync(chosen).ConfigureAwait(true);
        } else {
            await ResumeAsync(chosen).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Ctrl+Shift+P, Pause or resume over every torrent: Pause all when any torrent runs, Resume all when none does,
    /// whatever the Show filter hides, with what those items say.
    /// </summary>
    internal async Task PauseOrResumeAllAsync() {
        var all = _torrents.GetSnapshot();
        if (all.Count == 0) {
            Announcer.Announce(TorrentActions.NoTorrents, AnnouncementPriority.Medium);
            return;
        }

        if (TorrentActions.Toggle(all) == ToggleAction.Pause) {
            await PauseAllAsync().ConfigureAwait(true);
        } else {
            await ResumeAllAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Torrent, then Pause all: pauses every torrent and says how many.</summary>
    internal async Task PauseAllAsync() {
        // Every torrent, whatever the Show filter hides, as the engine has them now.
        var all = _torrents.GetSnapshot();
        if (all.Count == 0) {
            Announcer.Announce(TorrentActions.NoTorrents, AnnouncementPriority.Medium);
            return;
        }

        try {
            await _torrents.PauseAllAsync().ConfigureAwait(true);
        } catch (Exception ex) when (ex is not OperationCanceledException) {
            Logger.Error(ex, "Pausing every torrent failed");
            Finish(TorrentActions.PauseFailed(all), null);
            return;
        }

        Finish(null, TorrentActions.Paused(all));
    }

    /// <summary>
    /// Torrent, then Resume all: resumes every torrent and says how many, or that the kill switch refused it, or
    /// which still don't fit on their drive.
    /// </summary>
    internal async Task ResumeAllAsync() {
        // Every torrent, whatever the Show filter hides, as the engine has them now.
        var all = _torrents.GetSnapshot();
        if (all.Count == 0) {
            Announcer.Announce(TorrentActions.NoTorrents, AnnouncementPriority.Medium);
            return;
        }

        ResumeResult result;
        try {
            result = await _torrents.ResumeAllAsync().ConfigureAwait(true);
        } catch (Exception ex) when (ex is not OperationCanceledException) {
            Logger.Error(ex, "Resuming every torrent failed");
            Finish(TorrentActions.ResumeFailed(all), null);
            return;
        }

        if (!IsAlive) {
            return;
        }

        // Which ones didn't fit: the service says only that some didn't, and leaves them in Error.
        TorrentList.RefreshNow();
        var now = TorrentList.Model.All.ToDictionary(static torrent => torrent.Id);
        var results = all.Select(torrent => (torrent, result switch {
            ResumeResult.NotEnoughSpace when now.TryGetValue(torrent.Id, out var after)
                && after.Status == TorrentStatus.Error => ResumeResult.NotEnoughSpace,
            ResumeResult.NotEnoughSpace => ResumeResult.Resumed,
            _ => result,
        })).ToList();
        Finish(null, TorrentActions.ResumeReport(results));
    }

    /// <summary>
    /// Torrent, then Remove (Delete): asks first, then removes the chosen torrents, keeping or deleting their files
    /// as the user said, and says so.
    /// </summary>
    internal async Task RemoveChosenAsync() {
        var chosen = ChosenTorrents;
        if (chosen.Count == 0) {
            Announcer.Announce(TorrentActions.NothingSelected, AnnouncementPriority.Medium);
            return;
        }

        RemoveChoice choice;
        using (var dialog = RemoveConfirmation.Create(this, chosen)) {
            choice = RemoveConfirmation.ChoiceFor(ShowModal(dialog));
        }

        if (choice == RemoveChoice.Cancel) {
            return;
        }

        var deleteFiles = choice == RemoveChoice.Delete;
        List<TorrentInfo> removed = [];
        List<TorrentInfo> failed = [];
        var filesLeft = 0;
        foreach (var torrent in chosen) {
            try {
                filesLeft += await _torrents.RemoveAsync(torrent.Id, deleteFiles).ConfigureAwait(true);
                removed.Add(torrent);
            } catch (Exception ex) when (ex is not OperationCanceledException) {
                Logger.Error(ex, "Removing torrent {Id} failed, files deleted: {DeleteFiles}", torrent.Id, deleteFiles);
                failed.Add(torrent);
            }
        }

        // The torrents are gone either way; the files another program holds are told of so the user can delete them.
        List<string> errors = [];
        if (failed.Count > 0) {
            errors.Add(TorrentActions.RemoveFailed(failed));
        }

        if (filesLeft > 0) {
            errors.Add(TorrentActions.FilesLeft(filesLeft));
        }

        Finish(
            errors.Count > 0 ? String.Join("\n\n", errors) : null,
            removed.Count > 0 ? TorrentActions.Removed(removed, deleteFiles) : null
        );
    }

    /// <summary>
    /// Torrent, then Open download folder (Ctrl+E): opens the focused torrent's folder in Explorer, or the default
    /// download folder when no torrent is chosen. A folder that isn't there is shown as an error.
    /// </summary>
    internal void OpenDownloadFolder() {
        var chosen = ChosenTorrents;
        var folder = TorrentList.FocusedTorrent?.SavePath
            ?? (chosen.Count > 0 ? chosen[0].SavePath : null)
            ?? _settings.Current.General.DownloadFolder;

        if (!Directory.Exists(folder)) {
            ShowError(TorrentActions.FolderMissing(folder));
        } else if (!OpenFolder(folder)) {
            Logger.Warning("Windows couldn't open the folder {Folder}", folder);
            ShowError(TorrentActions.FolderNotOpened(folder));
        }
    }

    /// <summary>
    /// Torrent, then Details (or Enter on a row): the Details dialog of the focused torrent, else the first
    /// selected one. A torrent removed meanwhile is said to be gone.
    /// </summary>
    internal async Task ShowDetailsAsync() {
        var chosen = ChosenTorrents;
        var torrent = TorrentList.FocusedTorrent ?? (chosen.Count > 0 ? chosen[0] : null);
        if (torrent is null) {
            Announcer.Announce(TorrentActions.NothingSelected, AnnouncementPriority.Medium);
            return;
        }

        // Enter pressed again while the details are read opens one dialog, not two.
        if (_showingDetails) {
            return;
        }

        _showingDetails = true;
        try {
            TorrentDetails? details;
            IReadOnlyList<PeerDetails> peers;
            try {
                details = await _torrents.GetDetailsAsync(torrent.Id).ConfigureAwait(true);
                peers = details is null ? [] : await _torrents.GetPeersAsync(torrent.Id).ConfigureAwait(true);
            } catch (Exception ex) when (ex is not OperationCanceledException) {
                Logger.Error(ex, "Reading the details of torrent {Id} failed", torrent.Id);
                Finish(TorrentActions.DetailsFailed(torrent), null);
                return;
            }

            if (!IsAlive) {
                return;
            }

            if (details is null) {
                Finish(null, TorrentActions.Gone(torrent));
                return;
            }

            using var dialog = new DetailsDialog(this, _torrents, details, peers);
            ShowModal(dialog);
        } finally {
            _showingDetails = false;
        }
    }

    /// <summary>
    /// The context menu: the Torrent menu's items, popped up at the focused row, or at the list's top left when
    /// no row has the focus.
    /// </summary>
    internal void ShowContextMenu() => ShowPopupMenu(_contextMenu, ContextMenuPosition());

    /// <summary>
    /// Where the context menu opens, in the list's client area: under the start of the focused row, scrolled into
    /// view first, or the list's top left.
    /// </summary>
    internal Point ContextMenuPosition() {
        var focused = TorrentList.FocusedItem;
        if (focused >= 0 && focused < TorrentList.ItemCount) {
            TorrentList.EnsureVisible(focused);
            if (TorrentList.GetItemRect(focused) is { } rect) {
                return new Point(rect.X, rect.Y + rect.Height);
            }
        }

        return new Point(0, 0);
    }

    /// <summary>
    /// Shows the window, restores it if it's minimized and brings it to the front, as when another copy of Ondine
    /// was started.
    /// </summary>
    public void BringToFront() {
        if (IsMinimized) {
            Restore();
        }

        Show();
        Raise();
    }

    /// <summary>
    /// Brings the window to the front, as <see cref="BringToFront"/> does, with the focus in the list: the tray's
    /// Show and the global show/hide key.
    /// </summary>
    public void ShowAndFocus() {
        BringToFront();
        TorrentList.SetFocus();
    }

    /// <summary>Whether the window is the one in front, which the keyboard goes to, shown and not minimized.</summary>
    public bool IsInFront => IsShown && !IsMinimized && GetForegroundWindow() == NativeHandle;

    /// <summary>
    /// Raised when the window really closes, Ondine with it: closed with close to tray off, File or the tray's
    /// Exit, or Windows ending the session. Not raised when it's hidden in the tray, or rebuilt.
    /// </summary>
    public event EventHandler? Exiting;

    /// <summary>
    /// Whether closing the window hides it in the tray instead; asked each time it's closed. The tray icon applies the
    /// setting, through <see cref="MainWindowHost"/>.
    /// </summary>
    internal Func<bool> HideOnClose { get; set; } = static () => false;

    /// <summary>File, then Exit, and the tray's Exit: closes the window and Ondine, close to tray or not.</summary>
    public void Exit() {
        _exiting = true;
        if (!Close()) {
            _exiting = false;
        }
    }

    /// <summary>
    /// Removes every handler the window added to the engine, the kill switch and the metered-network watch, stops
    /// its timer and destroys it.
    /// </summary>
    public void Dispose() {
        Release();
        if (!IsDisposed && !IsBeingDeleted) {
            Destroy();
        }
    }

    /// <summary>Reads what the clipboard holds to add; tests replace it, so they leave the real clipboard alone.</summary>
    internal Func<ParsedInput> ClipboardInput { get; set; } = ReadClipboard;

    /// <summary>The Open dialog's filter: torrent files only.</summary>
    internal static string TorrentFileWildcard => _("Torrent files") + " (*.torrent)|*.torrent";

    /// <summary>
    /// The torrents on the clipboard: <c>.torrent</c> files copied in Explorer first, then magnet links in its
    /// text.
    /// </summary>
    internal static ParsedInput ReadClipboard() {
        if (Clipboard.HasFiles && Clipboard.GetFiles() is { Count: > 0 } files) {
            return InputParser.ParsePaths(files);
        }

        return Clipboard.HasText ? InputParser.ParseText(Clipboard.GetText()) : ParsedInput.Empty;
    }

    /// <summary>Whether a key is the paste key, Ctrl+V.</summary>
    internal static bool IsPasteKey(KeyCode key, KeyModifiers modifiers) =>
        key == (KeyCode)'V' && modifiers == KeyModifiers.Control;

    /// <summary>Whether a key is Ctrl+Shift+P, which pauses or resumes every torrent.</summary>
    internal static bool IsPauseOrResumeAllKey(KeyCode key, KeyModifiers modifiers) =>
        key == (KeyCode)'P' && modifiers == (KeyModifiers.Control | KeyModifiers.Shift);

    /// <summary>
    /// Ctrl+V: adds the <c>.torrent</c> files or the magnet links on the clipboard. With neither, says so.
    /// </summary>
    internal async Task PasteFromClipboardAsync() {
        var input = ClipboardInput();
        if (input.Requests.Count == 0) {
            Announcer.Announce(_("The clipboard has no magnet link or torrent file."), AnnouncementPriority.Medium);
            return;
        }

        await AddAsync(input).ConfigureAwait(true);
    }

    /// <summary>File, then Open torrent file: picks one or more <c>.torrent</c> files and adds them.</summary>
    internal async Task OpenTorrentFilesAsync() {
        IReadOnlyList<string> paths;
        using (var dialog = new FileDialog(
            this,
            _("Open torrent files"),
            wildcard: TorrentFileWildcard,
            style: FileDialogStyle.Open | FileDialogStyle.FileMustExist | FileDialogStyle.Multiple
        )) {
            if (ShowModal(dialog) != StandardId.Ok) {
                return;
            }

            paths = dialog.Paths;
        }

        await AddAsync(InputParser.ParsePaths(paths)).ConfigureAwait(true);
    }

    /// <summary>Adds the <c>.torrent</c> files among those dropped on the window.</summary>
    internal Task AddDroppedFilesAsync(IEnumerable<string> paths) => AddAsync(InputParser.ParsePaths(paths));

    /// <summary>
    /// Adds <paramref name="input"/> to the download folder, asking first about each torrent when "Ask where to
    /// save and which files" is on, then focuses the first new torrent and says what came of it.
    /// </summary>
    internal async Task AddAsync(ParsedInput input) {
        ArgumentNullException.ThrowIfNull(input);
        var summary = await _adds.AddAsync(input, _settings.Current.General.DownloadFolder, Prompt())
            .ConfigureAwait(true);
        Report(summary);
    }

    /// <summary>
    /// Adds what Ondine was started with, once the window is shown and the kill switch has made its first check;
    /// a rebuilt window adds nothing.
    /// </summary>
    internal async Task AddInitialRequestsAsync() {
        var summary = await _adds.AddInitialAsync(_settings.Current.General.DownloadFolder, Prompt())
            .ConfigureAwait(true);
        Report(summary);
    }

    /// <summary>Shows only the torrents <paramref name="filter"/> lets through, saves it and announces it.</summary>
    internal void SetFilter(ListFilter filter) {
        ShowFilter(filter);

        var shown = TorrentList.Model.Rows.Count;
        Announcer.Announce(
            _n("Showing {0}, {1} torrent", "Showing {0}, {1} torrents", shown, Formatting.FilterName(filter), shown),
            AnnouncementPriority.Medium
        );
    }

    /// <summary>
    /// The Show box changed: shows the filter at <paramref name="index"/> in it, as View, then Show does. An index
    /// outside the box (no choice) changes nothing.
    /// </summary>
    internal void ChooseFilterAt(int index) {
        if (index >= 0 && index < Filters.Length && Filters[index] != TorrentList.Model.Filter) {
            SetFilter(Filters[index]);
        }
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

    /// <summary>What the user is told when the torrent list couldn't be read at startup.</summary>
    internal static string UnreadableListMessage =>
        _("Ondine couldn't read its torrent list. Torrents you add now won't be kept. Restart Ondine to try again.");

    /// <summary>Whether the user is still to be told that the torrent list couldn't be read.</summary>
    internal bool UnreadableListPending => _unreadableListPending;

    /// <summary>
    /// The torrents of the last session couldn't be read: tells the user in an error box, now if the window is shown
    /// and free, else when they come back to it (from the tray, or once the dialog open now closes).
    /// </summary>
    internal void ReportUnreadableList() {
        _unreadableListPending = true;
        TellUnreadableList();
    }

    /// <summary>Opens the Columns dialog; OK saves the columns and rebuilds the list's.</summary>
    internal void ChooseColumns() {
        using var dialog = new ColumnsDialog(this, TorrentList.VisibleColumns);
        if (ShowModal(dialog) == StandardId.Ok) {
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

        // The license and responsibility lines go with the description: a license of its own would be a collapsed
        // pane.
        var info = new AboutDialogInfo {
            Name = about.Name,
            Version = about.Version,
            Description = $"{about.Description}\n{about.License}\n{about.Responsibility}",
            Copyright = about.Copyright,
            WebSite = new Uri(about.WebSite),
        };
        AboutBox.Show(info, this);
    }

    /// <summary>
    /// File, then Settings (Ctrl+,): the Settings dialog, open on <paramref name="page"/>. OK and Apply put the
    /// settings in force; a new interface language rebuilds this window once the dialog has closed.
    /// </summary>
    internal void ShowSettings(SettingsPage page = SettingsPage.General) {
        if (_showingSettings || !IsAlive) {
            return;
        }

        _showingSettings = true;
        bool languageChanged;
        try {
            using var dialog = new SettingsDialog(this, _settings.Current, _killSwitch, _adapters, page);
            if (_applier is not null) {
                dialog.Apply = _applier.ApplyAsync;
            }

            ShowModal(dialog);
            languageChanged = dialog.LanguageChanged;
        } finally {
            _showingSettings = false;
        }

        if (languageChanged && _applier is { } applier) {
            // Once this command has returned: the new window replaces this one, which is destroyed.
            var language = _settings.Current.General.Language;
            PostIfAlive(() => applier.ApplyLanguage(language));
        }
    }

    /// <summary>
    /// On the first start, and after settings that couldn't be read: asks whether to set up VPN protection, records in
    /// the settings that it asked, and opens Settings on its VPN protection page when the answer is yes. Once it's been
    /// answered, it asks nothing.
    /// </summary>
    internal void OfferVpnProtection() {
        if (!IsAlive || _settings.Current.Vpn.FirstRunPromptShown) {
            return;
        }

        bool setUp;
        using (var prompt = FirstRunPrompt.Create(this, _settings.ReadFailed)) {
            setUp = FirstRunPrompt.WantsSetup(ShowModal(prompt));
        }

        var current = _settings.Current;
        _settings.Update(current with { Vpn = current.Vpn with { FirstRunPromptShown = true } });
        if (setUp) {
            ShowSettings(SettingsPage.Vpn);
        }
    }

    /// <summary>
    /// Checks for an update and offers it. Help, then Check for updates (<paramref name="userAsked"/>) always shows a
    /// result: the Update available dialog, "up to date", or the failure. The quiet check on startup shows only an
    /// update, and only when the window is shown and free; otherwise it's told of when the user comes back.
    /// </summary>
    internal async Task CheckForUpdatesAsync(bool userAsked) {
        if (!IsAlive) {
            return;
        }

        var result = await _updates.CheckAsync().ConfigureAwait(true);
        if (!IsAlive) {
            return;
        }

        switch (result.Outcome) {
            case UpdateCheckOutcome.Available when result.Update is { } update:
                if (userAsked) {
                    ShowUpdate(update);
                } else {
                    OfferUpdate(update);
                }

                break;
            case UpdateCheckOutcome.UpToDate when userAsked:
                ShowUpToDate();
                break;
            case UpdateCheckOutcome.Failed when userAsked:
                ShowUpdateCheckFailed();
                break;
        }
    }

    /// <summary>
    /// What the quiet check found: shown now if the window is shown and free. Otherwise it's kept, and when the user
    /// comes back (the window returns from the tray, or the dialog open now closes) they're told it's there and choose
    /// for themselves to open it: a dialog the user didn't ask for never takes the focus on their return.
    /// </summary>
    internal void OfferUpdate(UpdateInfo update) {
        ArgumentNullException.ThrowIfNull(update);
        if (IsAlive && _modalDepth == 0 && !_showingUpdate && IsShown && !IsMinimized) {
            PostIfAlive(() => ShowUpdate(update));
            return;
        }

        PendingUpdate = update;
    }

    /// <summary>The Update available dialog for <paramref name="update"/>; when it starts the installer, exits.</summary>
    internal void ShowUpdate(UpdateInfo update) {
        ArgumentNullException.ThrowIfNull(update);
        if (!IsAlive || _showingUpdate) {
            return;
        }

        PendingUpdate = null;
        _showingUpdate = true;
        bool started;
        try {
            using var dialog = new UpdateDialog(this, _updates, update, AboutInfo.VersionOf(typeof(MainWindow).Assembly));
            ShowModal(dialog);
            started = dialog.InstallerStarted;
        } finally {
            _showingUpdate = false;
        }

        // The installer waits for Ondine to close: the normal way out, which saves the torrents first.
        if (started && IsAlive) {
            Exit();
        }
    }

    /// <summary>
    /// Help, then User manual (F1): the manual in the interface language, else the English one, in the default
    /// browser. A manual that isn't there, or one Windows can't open, is shown as an error.
    /// </summary>
    internal void ShowUserManual() {
        var language = InterfaceLanguage.Current;
        var manual = ManualLocator.Find(AppFolder, language);

        if (manual is null) {
            Logger.Warning("No user manual for {Language} under {Folder}", language,
                Path.Combine(AppFolder, ManualLocator.HelpFolderName));
            ShowError(_("Can't find the user manual. Reinstall Ondine to get it back."));
        } else if (!OpenManual(manual)) {
            Logger.Warning("Windows couldn't open the user manual {Manual}", manual);
            ShowError(_("Can't open the user manual."));
        }
    }

    /// <summary>Help, then Check for updates found no newer version: says so in a box, then through the live region.</summary>
    internal void ShowUpToDate() {
        if (!IsAlive) {
            return;
        }

        var message = _("Ondine is up to date.");
        using (var box = new MessageDialog(this, message, App.Name,
            MessageDialogStyle.Ok | MessageDialogStyle.IconInformation | MessageDialogStyle.Center)) {
            ShowModal(box);
        }

        Announcer.Announce(message, AnnouncementPriority.Medium);
    }

    /// <summary>
    /// Help, then Check for updates couldn't check: says so in an error box. While VPN protection blocks, the check
    /// goes nowhere, as nothing else does, and the box says so.
    /// </summary>
    internal void ShowUpdateCheckFailed() {
        if (IsAlive) {
            ShowError(_killSwitch.State == KillSwitchState.Blocked
                ? _("Ondine can't check for updates while VPN protection is blocking. Try again once the VPN is back.")
                : _("Ondine couldn't check for updates. Check your internet connection and try again later."));
        }
    }

    /// <summary>
    /// Tells the user of the update the quiet check kept, once the window is shown and in front of nothing else of
    /// Ondine's, without opening it: Help, then Check for updates opens it.
    /// </summary>
    private void TellPendingUpdate() {
        if (PendingUpdate is null || !IsAlive || _modalDepth > 0 || _showingUpdate || !IsShown || IsMinimized) {
            return;
        }

        // After the focus has moved back, so its own announcement doesn't cut this one off.
        PostIfAlive(() => {
            if (PendingUpdate is { } update && _modalDepth == 0) {
                PendingUpdate = null;
                Announcer.Announce(
                    _("Ondine {0} is available. To install it, choose Help, then Check for updates.", update.Version),
                    AnnouncementPriority.Medium
                );
            }
        });
    }

    /// <summary>
    /// Shows the error box of <see cref="ReportUnreadableList"/> once the window is shown and in front of nothing
    /// else of Ondine's.
    /// </summary>
    private void TellUnreadableList() {
        if (!_unreadableListPending || !IsAlive || _modalDepth > 0 || !IsShown || IsMinimized) {
            return;
        }

        PostIfAlive(() => {
            if (_unreadableListPending && _modalDepth == 0 && IsShown && !IsMinimized) {
                _unreadableListPending = false;
                ShowError(UnreadableListMessage);
            }
        });
    }

    /// <summary>
    /// Shows <paramref name="dialog"/> through <see cref="ShowModalDialog"/>, counting the dialogs open, so a quiet
    /// update check doesn't open its dialog on top of another.
    /// </summary>
    private int ShowModal(Dialog dialog) {
        _modalDepth++;
        try {
            return ShowModalDialog(dialog);
        } finally {
            _modalDepth--;
            if (_modalDepth == 0) {
                TellPendingUpdate();
                TellUnreadableList();
            }
        }
    }

    /// <summary>Pauses <paramref name="torrents"/>, then says so.</summary>
    private async Task PauseAsync(IReadOnlyList<TorrentInfo> torrents) {
        List<TorrentInfo> paused = [];
        List<TorrentInfo> failed = [];
        foreach (var torrent in torrents) {
            try {
                await _torrents.PauseAsync(torrent.Id).ConfigureAwait(true);
                paused.Add(torrent);
            } catch (Exception ex) when (ex is not OperationCanceledException) {
                Logger.Error(ex, "Pausing torrent {Id} failed", torrent.Id);
                failed.Add(torrent);
            }
        }

        Finish(
            failed.Count > 0 ? TorrentActions.PauseFailed(failed) : null,
            paused.Count > 0 ? TorrentActions.Paused(paused) : null
        );
    }

    /// <summary>
    /// Resumes <paramref name="torrents"/> one by one, then says what came of it. While the kill switch blocks,
    /// the first refusal ends it: none of them may start.
    /// </summary>
    private async Task ResumeAsync(IReadOnlyList<TorrentInfo> torrents) {
        List<(TorrentInfo, ResumeResult)> results = [];
        List<TorrentInfo> failed = [];
        foreach (var torrent in torrents) {
            ResumeResult result;
            try {
                result = await _torrents.ResumeAsync(torrent.Id).ConfigureAwait(true);
            } catch (Exception ex) when (ex is not OperationCanceledException) {
                Logger.Error(ex, "Resuming torrent {Id} failed", torrent.Id);
                failed.Add(torrent);
                continue;
            }

            results.Add((torrent, result));
            if (result == ResumeResult.BlockedByVpn) {
                break;
            }
        }

        var report = TorrentActions.ResumeReport(results);
        Finish(failed.Count > 0 ? TorrentActions.ResumeFailed(failed) : null, report.Length > 0 ? report : null);
    }

    /// <summary>
    /// After an action on torrents: shows the list as it is now, then the error, if any, then the announcement.
    /// The error comes first: an announcement made before the dialog opens would be cut off.
    /// </summary>
    private void Finish(string? error, string? announcement) {
        if (!IsAlive) {
            return;
        }

        TorrentList.RefreshNow();
        if (error is not null) {
            ShowError(error);
        }

        if (announcement is not null) {
            Announcer.Announce(announcement, AnnouncementPriority.Medium);
        }
    }

    /// <summary>Shows <paramref name="message"/> in an error box.</summary>
    private void ShowError(string message) {
        using var box = new MessageDialog(this, message, App.Name,
            MessageDialogStyle.Ok | MessageDialogStyle.IconError | MessageDialogStyle.Center);
        ShowModal(box);
    }

    /// <summary>Shows only the torrents <paramref name="filter"/> lets through and saves it, without a word.</summary>
    private void ShowFilter(ListFilter filter) {
        TorrentList.SetFilter(filter);
        _filterItems[filter].IsChecked = true;
        var index = Array.IndexOf(Filters, filter);
        if (FilterChoice.SelectedIndex != index) {
            FilterChoice.SelectedIndex = index;
        }

        SaveView(view => view with { Filter = filter });
        UpdateListName();
        UpdateStatusBar();
    }

    /// <summary>The Add torrent dialog, for each torrent in turn, when the settings ask for it; null otherwise.</summary>
    private Func<AddPrompt, AddChoice?>? Prompt() => _settings.Current.General.AskBeforeAdding ? AskAbout : null;

    private AddChoice? AskAbout(AddPrompt prompt) {
        using var dialog = new AddTorrentDialog(this, prompt);
        return ShowModal(dialog) == StandardId.Ok ? dialog.Choice : null;
    }

    /// <summary>
    /// After adding: focuses and selects the first new torrent (showing every torrent if the filter hides it),
    /// shows why any couldn't be added, then announces the rest.
    /// </summary>
    private void Report(AddSummary summary) {
        if (!IsAlive || summary.IsEmpty) {
            return;
        }

        TorrentList.RefreshNow();
        if (summary.FocusId is { } id) {
            if (!TorrentList.Model.Rows.Any(row => row.Id == id) && TorrentList.Model.All.Any(row => row.Id == id)) {
                ShowFilter(ListFilter.All);
            }

            TorrentList.FocusTorrent(id);
        }

        // The dialog first: an announcement made before it opens would be cut off.
        if (AddMessages.Problems(summary) is { } problems) {
            ShowError(problems);
        }

        var message = AddMessages.Announcement(summary);
        if (message.Length > 0) {
            Announcer.Announce(message, AnnouncementPriority.Medium);
        }
    }

    private static string ListName(ListFilter filter) => filter == ListFilter.All
        // TRANSLATORS: The torrent list's label. Its mnemonic must differ from the menu bar's and the Show box's.
        ? _("T&orrents")
        // TRANSLATORS: The torrent list's label with the Show filter; the same mnemonic as "T&orrents".
        : _("T&orrents: {0}", Formatting.FilterName(filter));

    // Raised on a thread-pool thread.
    private void OnTorrentEvent(object? sender, TorrentInfo torrent) => PostIfAlive(TorrentList.RefreshNow);

    // Raised on a thread-pool thread.
    private void OnNetworkChanged(object? sender, EventArgs e) => PostIfAlive(UpdateStatusBar);

    private bool IsAlive => !_released && !IsDisposed;

    /// <summary>
    /// Runs <paramref name="action"/> on the GUI thread, unless the window is gone by then. Called from any
    /// thread; once the event loop has ended there's nothing to update, and the event is dropped.
    /// </summary>
    private void PostIfAlive(Action action) => GuiThread.Post(action, () => IsAlive);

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
        _contextMenu.Dispose();
    }

    private void UpdateListName() {
        var name = ListName(TorrentList.Model.Filter);
        if (_listLabel.Label != name) {
            _listLabel.Label = name;
            _panel.Layout();
        }

        // Screen readers don't take a list's name from its label, so it gets the label's words, without the &.
        TorrentList.AccessibleName = name.Replace("&", "", StringComparison.Ordinal);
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
        // TRANSLATORS: In menus, keep the tab and the shortcut after it, which the menu shows and the keyboard
        // uses. The mnemonics (the letters after &) on each menu must differ from each other.
        var open = _("&Open torrent file...\tCtrl+O");
        AddItem(fileItems, file, open, async () => await OpenTorrentFilesAsync().ConfigureAwait(true));
        AddItem(fileItems, file, _("&Settings...\tCtrl+,"), () => ShowSettings());
        file.AppendSeparator();
        AddItem(fileItems, file, _("E&xit\tCtrl+Q"), Exit);
        bar.Append(file, _("&File"));

        var torrent = new Menu();
        AddTorrentItems(Level("Torrent"), torrent);
        bar.Append(torrent, _("&Torrent"));

        bar.Append(BuildViewMenu(), _("&View"));

        var help = new Menu();
        var helpItems = Level("Help");
        AddItem(helpItems, help, _("User &manual\tF1"), ShowUserManual);
        AddItem(helpItems, help, _("Check for &updates..."),
            async () => await CheckForUpdatesAsync(userAsked: true).ConfigureAwait(true));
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

        _filterItems[TorrentList.Model.Filter].IsChecked = true;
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

        // The old menu comes back with no menu bar owning it, so it's freed here.
        bar.Replace(ViewMenuPosition, BuildViewMenu(), _("&View"))?.Dispose();
    }

    private void CheckSortItems() {
        if (TorrentList.Model.SortBy is { } column && _sortItems.TryGetValue(column, out var item)) {
            item.IsChecked = true;
        } else if (_addedOrderItem is not null) {
            _addedOrderItem.IsChecked = true;
        }

        var directionItem = TorrentList.Model.Direction == SortDirection.Descending ? _descendingItem : _ascendingItem;
        if (directionItem is not null) {
            directionItem.IsChecked = true;
        }
    }

    /// <summary>
    /// The Torrent menu's items, on the menu bar and on the context menu alike. Details has no shortcut, so Enter
    /// isn't taken from the whole window: the list's own Enter opens it.
    /// </summary>
    private void AddTorrentItems(List<MenuItem> level, Menu menu) {
        AddItem(level, menu, _("&Pause or resume\tCtrl+P"), async () => await PauseOrResumeAsync().ConfigureAwait(true));
        AddItem(level, menu, _("&Remove...\tDelete"), async () => await RemoveChosenAsync().ConfigureAwait(true));
        AddItem(level, menu, _("&Details..."), async () => await ShowDetailsAsync().ConfigureAwait(true));
        AddItem(level, menu, _("Open download &folder\tCtrl+E"), OpenDownloadFolder);
        menu.AppendSeparator();
        AddItem(level, menu, _("P&ause all"), async () => await PauseAllAsync().ConfigureAwait(true));
        AddItem(level, menu, _("Resu&me all"), async () => await ResumeAllAsync().ConfigureAwait(true));
    }

    private List<MenuItem> Level(string name) {
        List<MenuItem> items = [];
        _menuLevels.Add((name, items));
        return items;
    }

    private static MenuItem AddItem(List<MenuItem> level, Menu menu, string label, Action action,
        MenuItemKind kind = MenuItemKind.Normal) {
        var item = menu.Append(StandardId.Any, label, kind: kind);
        item.Click += (_, _) => action();

        level.Add(item);
        return item;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint GetForegroundWindow();
}
