using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>
/// Sizes a report list's columns to its headings and cells, and the list to its rows: what the Add torrent and the
/// Details dialogs share. Every size comes from the text and from <see cref="Window.FromDip(Int32)"/>, so it scales
/// with the DPI.
/// </summary>
internal static class ListLayout {
    /// <summary>How many average characters a cell is measured up to: a longer path is shown in part.</summary>
    public const int WidestCellCharacters = 80;

    /// <summary>The space beside a cell's text, in device-independent pixels.</summary>
    public const int CellPadding = 16;

    /// <summary>
    /// The space beside a heading's text, which has its sort arrow and divider, in device-independent pixels.
    /// </summary>
    public const int HeadingPadding = 24;

    /// <summary>
    /// The room a list needs beyond its columns, for its border and scroll bar, in device-independent pixels.
    /// </summary>
    public const int ListPadding = 24;

    /// <summary>The room a check box takes before the first column's text, in device-independent pixels.</summary>
    public const int CheckBoxWidth = 24;

    /// <summary>
    /// Sizes each column of <paramref name="list"/> to fit its heading and its widest cell (up to
    /// <see cref="WidestCellCharacters"/>): exactly with <paramref name="narrow"/>, else only wider, so a reload never
    /// narrows a column under the user. Makes the list tall enough for its rows, from
    /// <paramref name="minimumRows"/> to <paramref name="maximumRows"/>, measured from the rows themselves.
    /// </summary>
    /// <remarks>
    /// A column made with "fit the heading" while it's the last one fills the list's whole width, so the widths are set
    /// here once every column is there.
    /// </remarks>
    /// <param name="owner">The window whose font measures the text.</param>
    /// <param name="list">The list.</param>
    /// <param name="headings">The columns' headings.</param>
    /// <param name="rows">The cells of each row, one per column.</param>
    /// <param name="minimumRows">The fewest rows the list makes room for.</param>
    /// <param name="maximumRows">The most rows the list makes room for; more scroll.</param>
    /// <param name="narrow">Whether a column may get narrower.</param>
    /// <param name="checkBoxes">Whether the rows have check boxes before the first column's text.</param>
    public static void Fit(Window owner, ListView list, IReadOnlyList<string> headings,
        IEnumerable<IReadOnlyList<string>> rows, int minimumRows, int maximumRows, bool narrow = true,
        bool checkBoxes = false) {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(headings);
        ArgumentNullException.ThrowIfNull(rows);

        var padding = owner.FromDip(CellPadding);
        var headingPadding = owner.FromDip(HeadingPadding);
        var widest = owner.GetTextExtent(new string('x', WidestCellCharacters)).Width;
        var all = rows.ToList();
        for (var column = 0; column < headings.Count; column++) {
            var extra = checkBoxes && column == 0 ? owner.FromDip(CheckBoxWidth) : 0;
            var cells = all.Count == 0
                ? 0
                : all.Max(row => Math.Min(owner.GetTextExtent(row[column]).Width, widest)) + padding + extra;
            var needed = Math.Max(owner.GetTextExtent(headings[column]).Width + headingPadding, cells);
            if (narrow ? needed != list.GetColumnWidth(column) : needed > list.GetColumnWidth(column)) {
                list.SetColumnWidth(column, needed);
            }
        }

        // wxWidgets asserts on the rectangle of a row that isn't there.
        var rowHeight = list.ItemCount > 0 && list.TryGetItemRect(0, out var row)
            ? row.Height
            : owner.GetTextExtent("x").Height + owner.FromDip(4);

        // One row more for the headings, and half a row to keep the last row clear of the edge.
        var visible = Math.Clamp((int)list.ItemCount, minimumRows, maximumRows) + 1;
        var width = Enumerable.Range(0, headings.Count).Sum(list.GetColumnWidth) + owner.FromDip(ListPadding);
        list.MinSize = new Size(width, (rowHeight * visible) + (rowHeight / 2));
    }
}
