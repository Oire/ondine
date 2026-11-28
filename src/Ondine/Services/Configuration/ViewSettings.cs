using Oire.Ondine.Ui;

namespace Oire.Ondine.Services.Configuration;

/// <summary>How the torrent list looks: its columns, its sort and its Show filter.</summary>
internal sealed record ViewSettings {
    /// <summary>Every column, in the default order.</summary>
    public static IReadOnlyList<ColumnId> DefaultColumns { get; } = Enum.GetValues<ColumnId>();

    /// <summary>The visible columns, in the order they're shown.</summary>
    public IReadOnlyList<ColumnId> Columns { get; set; } = DefaultColumns;

    /// <summary>The column the list is sorted by, or null for the order torrents were added in.</summary>
    public ColumnId? SortBy { get; set; }

    public SortDirection SortDirection { get; set; } = SortDirection.Ascending;

    /// <summary>Which torrents the list shows.</summary>
    public ListFilter Filter { get; set; } = ListFilter.All;
}
