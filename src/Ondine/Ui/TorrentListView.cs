using System.ComponentModel;
using Oire.Ondine.Engine;
using WxKit;
// ListCtrl.Columns, the list's own columns, hides Ondine's Columns inside a list.
using ColumnInfo = Oire.Ondine.Ui.Columns;

namespace Oire.Ondine.Ui;

/// <summary>
/// The torrent list: a virtual report-view list fed from <see cref="TorrentListModel"/>, since wxKit binds
/// neither <c>GetItemData</c> nor <c>SortItems</c>. Every second it takes the engine's snapshot and updates the
/// rows in place, keeping the focus and the selection on the same torrents.
/// </summary>
internal sealed class TorrentListView: ListView, IDisposable {
    /// <summary>How often the list takes a new snapshot.</summary>
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private readonly Func<IReadOnlyList<TorrentInfo>> _snapshot;
    private readonly Timer _timer = new();
    private readonly HashSet<string> _knownIds = [];
    private IReadOnlyList<ColumnId> _columns = [];
    private bool _disposed;

    /// <summary>Space was pressed, and the list hasn't yet said what it made of it.</summary>
    private bool _spaceDown;

    /// <param name="parent">The window it goes in.</param>
    /// <param name="snapshot">Where the torrents come from: the engine's snapshot, in added order.</param>
    /// <param name="columns">The columns to show, in order.</param>
    /// <param name="model">The rows, sorted and filtered as the settings say.</param>
    public TorrentListView(Window parent, Func<IReadOnlyList<TorrentInfo>> snapshot, IEnumerable<ColumnId> columns,
        TorrentListModel model)
        : base(parent, style: ListCtrlStyle.Report | ListCtrlStyle.Virtual) {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        Model = model ?? throw new ArgumentNullException(nameof(model));
        SetColumns(columns);
        _timer.Tick += (_, _) => RefreshNow();

        KeyDown += OnKeyDown;
        ItemActivated += (_, _) => {
            var fromSpace = _spaceDown;
            _spaceDown = false;
            if (!fromSpace) {
                RowOpened?.Invoke(this, EventArgs.Empty);
            }
        };

        // Space with nothing selected, or with a modifier, comes as a plain key instead of ItemActivated.
        ItemKeyDown += (_, e) => {
            _spaceDown = false;
            e.Skip();
        };
        LeftDown += (_, e) => {
            _spaceDown = false;
            e.Skip();
        };
    }

    /// <summary>Raised after every refresh, on the GUI thread.</summary>
    public event EventHandler? Refreshed;

    /// <summary>
    /// Raised for Enter, whether or not the focused row is selected, and for a double-click on a row; never for
    /// Space, which only selects.
    /// </summary>
    public event EventHandler? RowOpened;

    /// <summary>The rows.</summary>
    public TorrentListModel Model { get; }

    /// <summary>The columns shown, in order; Name first.</summary>
    public IReadOnlyList<ColumnId> VisibleColumns => _columns;

    /// <summary>The focused torrent, or null.</summary>
    public TorrentInfo? FocusedTorrent {
        get {
            var focused = FocusedItem;
            return focused >= 0 && focused < Model.Rows.Count ? Model.Rows[(int)focused] : null;
        }
    }

    /// <summary>The selected torrents, in the list's order.</summary>
    public IReadOnlyList<TorrentInfo> SelectedTorrents => [.. SelectedIndexes().Select(index => Model.Rows[index])];

    /// <summary>Starts taking a snapshot every second.</summary>
    public void StartUpdating() => _timer.Start(RefreshInterval);

    /// <summary>Stops taking a snapshot every second; for tests that drive the refreshes themselves.</summary>
    internal void StopUpdating() => _timer.Stop();

    /// <summary>Stops the timer. The list itself goes with its window.</summary>
    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _timer.Dispose();
    }

    /// <summary>Takes a snapshot now and shows it.</summary>
    public void RefreshNow() {
        if (_disposed || IsDisposed) {
            return;
        }

        RememberSelection();
        var selection = Model.Update(_snapshot());
        Apply(selection);

        var added = Model.All.Count(torrent => _knownIds.Add(torrent.Id));
        if (added > 0) {
            WidenNameColumn();
        }

        Refreshed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Sorts the rows; the focus and the selection stay on the same torrents.</summary>
    public void Sort(ColumnId? column, SortDirection direction) {
        RememberSelection();
        Apply(Model.Sort(column, direction));
        ShowSortIndicatorFor(column, direction);
    }

    /// <summary>Shows only the torrents <paramref name="filter"/> lets through.</summary>
    public void SetFilter(ListFilter filter) {
        RememberSelection();
        Apply(Model.SetFilter(filter));
    }

    /// <summary>Focuses and selects the torrent with <paramref name="id"/>, if a row shows it.</summary>
    public void FocusTorrent(string id) {
        ArgumentNullException.ThrowIfNull(id);
        Apply(Model.FocusTorrent(id));
    }

    /// <summary>
    /// Focuses the torrent with <paramref name="focusedId"/> and selects those with <paramref name="selectedIds"/>,
    /// as far as rows show them.
    /// </summary>
    public void Choose(string? focusedId, IEnumerable<string> selectedIds) => Apply(Model.Choose(focusedId, selectedIds));

    /// <summary>
    /// Replaces the columns with <paramref name="columns"/>, Name first. Each fits its heading and the widest
    /// values it typically shows, in the interface language; Name is then widened to fit the longest name.
    /// </summary>
    public void SetColumns(IEnumerable<ColumnId> columns) {
        _columns = ColumnInfo.Arrange(columns);
        DeleteAllColumns();

        foreach (var column in _columns) {
            AppendColumn(ColumnInfo.Heading(column), width: 0);
        }

        FitHeadings();
        FitSamples();
        WidenNameColumn();
        ShowSortIndicatorFor(Model.SortBy, Model.Direction);
        Refresh();
    }

    /// <summary>The text of a cell, as the list shows it.</summary>
    public string CellText(int row, ColumnId column) => ColumnInfo.Cell(Model.Rows[row], column);

    protected override string OnGetItemText(int item, int column) =>
        item >= 0 && item < Model.Rows.Count && column >= 0 && column < _columns.Count
            ? ColumnInfo.Cell(Model.Rows[item], _columns[column])
            : String.Empty;

    /// <summary>
    /// wxWidgets raises ItemActivated for Enter and for Space, and only while a row is selected (its list control's
    /// <c>LVN_KEYDOWN</c> handling). Enter is taken here, before the list sees it, so it opens the focused row
    /// even when nothing is selected; Space goes on to the list, which selects the focused row, and the
    /// ItemActivated it brings is let go.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e) {
        _spaceDown = e.KeyCode == KeyCode.Space;
        if (!HandleKey(e.KeyCode, e.Modifiers)) {
            e.Skip();
        }
    }

    /// <summary>
    /// A key pressed in the list, with the modifiers held: Enter alone, or the keypad's Enter, raises
    /// <see cref="RowOpened"/> and is taken. Enter with Ctrl, Alt, Shift or Windows goes on to wxWidgets, which
    /// does nothing with it in a list (it leaves Enter and Space with a modifier to their predefined meanings), so
    /// Alt+Enter stays free; so does every other key.
    /// </summary>
    /// <remarks>
    /// wxWidgets reads the modifiers from the keyboard's state, so a key message sent in a test arrives with
    /// whatever modifier is physically held; tests call this instead.
    /// </remarks>
    /// <returns>True when the list took the key, false when it goes on to wxWidgets.</returns>
    internal bool HandleKey(KeyCode key, KeyModifiers modifiers) {
        if (key is not (KeyCode.Return or KeyCode.NumpadEnter) || modifiers != KeyModifiers.None) {
            return false;
        }

        RowOpened?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void RememberSelection() => Model.Remember((int)FocusedItem, SelectedIndexes());

    private List<int> SelectedIndexes() {
        List<int> selected = [];
        foreach (var index in SelectedIndices) {
            if (index < Model.Rows.Count) {
                selected.Add(index);
            }
        }

        return selected;
    }

    /// <summary>
    /// Shows the rows and puts the focus and the selection where <paramref name="selection"/> says, changing
    /// only what differs, so a screen reader isn't told of a focus that didn't move.
    /// </summary>
    private void Apply(ListSelection selection) {
        var count = Model.Rows.Count;
        if (ItemCount != count) {
            ItemCount = count;
        }

        if (count > 0) {
            RefreshItems(0, count - 1);
        }

        var wanted = selection.Selected.ToHashSet();
        foreach (var index in SelectedIndexes().Where(index => !wanted.Contains(index))) {
            Select(index, select: false);
        }

        foreach (var index in wanted.Where(index => !IsSelected(index))) {
            Select(index, select: true);
        }

        if (selection.Focused >= 0 && FocusedItem != selection.Focused) {
            FocusedItem = selection.Focused;
        }
    }

    private void ShowSortIndicatorFor(ColumnId? column, SortDirection direction) {
        var index = column is { } id ? _columns.ToList().IndexOf(id) : -1;
        SortIndicator = index >= 0
            ? new ListSortIndicator(
                index,
                direction == SortDirection.Ascending ? ListSortDirection.Ascending : ListSortDirection.Descending
            )
            : null;
    }

    /// <summary>
    /// Fits every column to its heading. wxWidgets' "fit the heading" stretches the last column over the rest of
    /// the list, so a spare column is last while they're fitted, and goes afterwards.
    /// </summary>
    private void FitHeadings() {
        var spare = (int)AppendColumn(String.Empty, width: 0);
        for (var column = 0; column < spare; column++) {
            SetColumnWidth(column, ColumnInfo.FitHeading);
        }

        DeleteColumn(spare);
    }

    /// <summary>
    /// Widens every column but Name, which <see cref="WidenNameColumn"/> takes care of, to fit its
    /// <see cref="ColumnInfo.Samples"/>, so a value such as "Downloading" or "1023 MB" isn't cut short. Exact
    /// widths don't stretch the last column, as "fit the heading" does.
    /// </summary>
    private void FitSamples() {
        for (var column = 0; column < _columns.Count; column++) {
            var needed = ColumnInfo.Samples(_columns[column])
                .Select(sample => GetTextExtent(sample).Width + CellPadding)
                .DefaultIfEmpty(0)
                .Max();

            if (needed > GetColumnWidth(column)) {
                SetColumnWidth(column, needed);
            }
        }
    }

    /// <summary>The room a report-view cell keeps around its text, on both sides.</summary>
    private int CellPadding => FromDip(16);

    /// <summary>Widens Name, never narrows it, to fit its heading and every name.</summary>
    private void WidenNameColumn() {
        if (Columns.Count == 0) {
            return;
        }

        var needed = Model.All
            .Select(torrent => GetTextExtent(ColumnInfo.Cell(torrent, ColumnId.Name)).Width + CellPadding)
            .DefaultIfEmpty(0)
            .Max();

        if (needed > GetColumnWidth(0)) {
            SetColumnWidth(0, needed);
        }
    }
}
