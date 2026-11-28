using Oire.Ondine.Engine;

namespace Oire.Ondine.Ui;

/// <summary>
/// The rows of the torrent list, in plain logic with no wxKit: it takes the engine's snapshot every second, keeps
/// the rows in a stable order, applies the Show filter, and says which rows to focus and select afterwards.
/// </summary>
/// <remarks>
/// The rows are in the order the torrents were added, or by the chosen column and direction. They're sorted only
/// when <see cref="Sort"/> is called: a changing value never moves a row by itself, and a new torrent goes at the
/// end until the next sort. The focus and selection follow the torrents, not the indexes.
/// </remarks>
internal sealed class TorrentListModel {
    private readonly List<string> _order = [];
    private Dictionary<string, TorrentInfo> _byId = [];
    private List<string> _addedOrder = [];
    private List<TorrentInfo> _rows = [];
    private string? _focusedId;
    private HashSet<string> _selectedIds = [];

    public TorrentListModel(ColumnId? sortBy = null, SortDirection direction = SortDirection.Ascending,
        ListFilter filter = ListFilter.All) {
        SortBy = sortBy;
        Direction = direction;
        Filter = filter;
    }

    /// <summary>The column the rows are sorted by, or null for the order the torrents were added in.</summary>
    public ColumnId? SortBy { get; private set; }

    public SortDirection Direction { get; private set; }

    /// <summary>Which torrents the rows show.</summary>
    public ListFilter Filter { get; private set; }

    /// <summary>The rows shown, in order.</summary>
    public IReadOnlyList<TorrentInfo> Rows => _rows;

    /// <summary>Every torrent of the last snapshot, the ones the filter leaves out included.</summary>
    public IReadOnlyList<TorrentInfo> All => [.. _addedOrder.Select(id => _byId[id])];

    /// <summary>How many torrents the last snapshot had, the ones the filter leaves out included.</summary>
    public int TotalCount => _byId.Count;

    /// <summary>The focused torrent's Id, or null for none.</summary>
    public string? FocusedId => _focusedId;

    /// <summary>
    /// Notes which torrents the user has focused and selected, by the rows' current indexes, so the next update
    /// can find them again wherever they move.
    /// </summary>
    public void Remember(int focused, IEnumerable<int> selected) {
        ArgumentNullException.ThrowIfNull(selected);
        _focusedId = focused >= 0 && focused < _rows.Count ? _rows[focused].Id : null;
        _selectedIds = [.. selected.Where(index => index >= 0 && index < _rows.Count).Select(index => _rows[index].Id)];
    }

    /// <summary>Focuses and selects the torrent with <paramref name="id"/>, if a row shows it.</summary>
    /// <returns>The rows to focus and select now.</returns>
    public ListSelection FocusTorrent(string id) {
        var index = _rows.FindIndex(row => row.Id == id);
        if (index < 0) {
            return Restore(RowIds());
        }

        _focusedId = id;
        _selectedIds = [id];
        return new ListSelection(index, [index]);
    }

    /// <summary>
    /// Focuses the torrent with <paramref name="focusedId"/> and selects those with <paramref name="selectedIds"/>,
    /// as far as rows show them: what a window rebuilt for a language change takes over from the old one.
    /// </summary>
    /// <returns>The rows to focus and select now.</returns>
    public ListSelection Choose(string? focusedId, IEnumerable<string> selectedIds) {
        ArgumentNullException.ThrowIfNull(selectedIds);
        var shown = RowIds().ToHashSet();
        _focusedId = focusedId is not null && shown.Contains(focusedId) ? focusedId : _focusedId;
        _selectedIds = [.. selectedIds.Where(shown.Contains)];
        return Restore(RowIds());
    }

    /// <summary>
    /// Takes a new snapshot, in the order the torrents were added. The rows keep their order; torrents that are
    /// gone leave it, and new ones go at the end.
    /// </summary>
    /// <returns>The rows to focus and select now.</returns>
    public ListSelection Update(IReadOnlyList<TorrentInfo> snapshot) {
        ArgumentNullException.ThrowIfNull(snapshot);
        var previous = RowIds();
        _byId = [];

        foreach (var torrent in snapshot) {
            _byId.TryAdd(torrent.Id, torrent);
        }

        _addedOrder = [.. snapshot.Select(static torrent => torrent.Id).Distinct()];
        _order.RemoveAll(id => !_byId.ContainsKey(id));
        var known = _order.ToHashSet();
        _order.AddRange(_addedOrder.Where(id => !known.Contains(id)));

        Rebuild();
        return Restore(previous);
    }

    /// <summary>
    /// Sorts the rows by <paramref name="column"/>, or puts them in the order the torrents were added when it's
    /// null. Equal values keep the order the torrents were added in.
    /// </summary>
    /// <returns>The rows to focus and select now; the same torrents as before.</returns>
    public ListSelection Sort(ColumnId? column, SortDirection direction) {
        var previous = RowIds();
        SortBy = column;
        Direction = direction;

        var added = new Dictionary<string, int>(_addedOrder.Count);
        for (var index = 0; index < _addedOrder.Count; index++) {
            added[_addedOrder[index]] = index;
        }

        List<string> sorted;

        if (column is { } by) {
            var comparer = Comparer<TorrentInfo>.Create((a, b) => Compare(by, a, b));
            var ordered = direction == SortDirection.Descending
                ? _order.OrderByDescending(id => _byId[id], comparer)
                : _order.OrderBy(id => _byId[id], comparer);

            // Equal values keep the order they were added in, whichever way the sort goes.
            sorted = [.. ordered.ThenBy(id => added[id])];
        } else {
            sorted = direction == SortDirection.Descending
                ? [.. _order.OrderByDescending(id => added[id])]
                : [.. _order.OrderBy(id => added[id])];
        }

        _order.Clear();
        _order.AddRange(sorted);
        Rebuild();
        return Restore(previous);
    }

    /// <summary>Shows only the torrents <paramref name="filter"/> lets through.</summary>
    /// <returns>
    /// The rows to focus and select now. When the focused torrent leaves the rows, the focus goes to the next row
    /// that stays, or the previous one at the end.
    /// </returns>
    public ListSelection SetFilter(ListFilter filter) {
        var previous = RowIds();
        Filter = filter;
        Rebuild();
        return Restore(previous);
    }

    /// <summary>Whether <paramref name="filter"/> shows <paramref name="torrent"/>.</summary>
    public static bool Matches(ListFilter filter, TorrentInfo torrent) {
        ArgumentNullException.ThrowIfNull(torrent);

        return filter switch {
            ListFilter.Downloading => torrent.Status == TorrentStatus.Downloading
                || (!torrent.IsComplete && torrent.Status is TorrentStatus.FetchingDetails
                    or TorrentStatus.Checking or TorrentStatus.Queued),
            ListFilter.Seeding => torrent.Status == TorrentStatus.Seeding
                || (torrent.IsComplete && torrent.Status is TorrentStatus.Checking or TorrentStatus.Queued),
            ListFilter.Paused => torrent.Status is TorrentStatus.Paused or TorrentStatus.PausedMetered
                or TorrentStatus.BlockedByVpn,
            ListFilter.WithErrors => torrent.Status == TorrentStatus.Error,
            _ => true,
        };
    }

    /// <summary>Orders two torrents by <paramref name="column"/>, ascending. An unknown time left comes last.</summary>
    public static int Compare(ColumnId column, TorrentInfo a, TorrentInfo b) {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        return column switch {
            ColumnId.Name => String.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase),
            ColumnId.Status => a.Status.CompareTo(b.Status),
            ColumnId.Progress => a.Progress.CompareTo(b.Progress),
            ColumnId.Size => a.Size.CompareTo(b.Size),
            ColumnId.DownloadSpeed => a.DownloadRate.CompareTo(b.DownloadRate),
            ColumnId.UploadSpeed => a.UploadRate.CompareTo(b.UploadRate),
            ColumnId.Seeds => Swarm(a.SeedsConnected, a.SeedsTotal, b.SeedsConnected, b.SeedsTotal),
            ColumnId.Peers => Swarm(a.PeersConnected, a.PeersTotal, b.PeersConnected, b.PeersTotal),
            ColumnId.TimeLeft => (a.TimeLeft ?? TimeSpan.MaxValue).CompareTo(b.TimeLeft ?? TimeSpan.MaxValue),
            _ => a.Ratio.CompareTo(b.Ratio),
        };
    }

    private static int Swarm(int connectedA, int? totalA, int connectedB, int? totalB) {
        var compared = connectedA.CompareTo(connectedB);
        return compared != 0 ? compared : (totalA ?? -1).CompareTo(totalB ?? -1);
    }

    private List<string> RowIds() => [.. _rows.Select(static row => row.Id)];

    private void Rebuild() =>
        _rows = [.. _order.Select(id => _byId[id]).Where(torrent => Matches(Filter, torrent))];

    /// <summary>
    /// The rows that now show the remembered torrents. A focused torrent no longer shown passes the focus to the
    /// next row of <paramref name="previous"/> still shown, or else the previous one; when nothing else stays
    /// selected, that row is selected too.
    /// </summary>
    private ListSelection Restore(List<string> previous) {
        var indexes = new Dictionary<string, int>(_rows.Count);
        for (var index = 0; index < _rows.Count; index++) {
            indexes[_rows[index].Id] = index;
        }

        var focused = -1;
        var moved = false;

        if (_focusedId is not null) {
            if (indexes.TryGetValue(_focusedId, out var index)) {
                focused = index;
            } else {
                focused = Neighbor(previous, _focusedId, indexes);
                moved = true;
            }
        }

        List<int> selected = [.. _selectedIds.Where(indexes.ContainsKey).Select(id => indexes[id]).Order()];

        if (moved && focused >= 0 && selected.Count == 0) {
            selected.Add(focused);
        }

        _focusedId = focused >= 0 ? _rows[focused].Id : null;
        _selectedIds = [.. selected.Select(index => _rows[index].Id)];
        return new ListSelection(focused, selected);
    }

    /// <summary>
    /// The row of the first torrent after <paramref name="gone"/> in <paramref name="previous"/> that's still
    /// shown, or else the last one before it, or -1.
    /// </summary>
    private static int Neighbor(List<string> previous, string gone, Dictionary<string, int> indexes) {
        var position = previous.IndexOf(gone);
        if (position < 0) {
            return -1;
        }

        for (var next = position + 1; next < previous.Count; next++) {
            if (indexes.TryGetValue(previous[next], out var index)) {
                return index;
            }
        }

        for (var before = position - 1; before >= 0; before--) {
            if (indexes.TryGetValue(previous[before], out var index)) {
                return index;
            }
        }

        return -1;
    }
}
