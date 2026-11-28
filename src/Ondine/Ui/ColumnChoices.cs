namespace Oire.Ondine.Ui;

/// <summary>
/// What the Columns dialog edits, in plain logic: every column, in order, with whether it's shown. The shown
/// columns come first in their order, then the hidden ones in the default order. Name is always first and always
/// shown: it can't be hidden or moved.
/// </summary>
internal sealed class ColumnChoices {
    private readonly List<ColumnChoice> _items;

    /// <param name="visible">The columns the list shows, in order, as <c>AppSettings.View</c> keeps them.</param>
    public ColumnChoices(IEnumerable<ColumnId>? visible) {
        var shown = Columns.Arrange(visible);
        var hidden = Enum.GetValues<ColumnId>().Where(id => !shown.Contains(id));
        _items = [
            .. shown.Select(static id => new ColumnChoice(id, IsVisible: true)),
            .. hidden.Select(static id => new ColumnChoice(id, IsVisible: false)),
        ];
    }

    /// <summary>Every column, in the dialog's order.</summary>
    public IReadOnlyList<ColumnChoice> Items => _items;

    /// <summary>The columns to show, in order, for <c>AppSettings.View.Columns</c>.</summary>
    public IReadOnlyList<ColumnId> VisibleColumns =>
        [.. _items.Where(static item => item.IsVisible).Select(static item => item.Id)];

    /// <summary>Shows or hides the column at <paramref name="index"/>.</summary>
    /// <returns>False for Name, which stays shown, or an index out of range.</returns>
    public bool Toggle(int index) {
        if (!CanChange(index)) {
            return false;
        }

        _items[index] = _items[index] with { IsVisible = !_items[index].IsVisible };
        return true;
    }

    /// <summary>Sets whether the column at <paramref name="index"/> is shown.</summary>
    /// <returns>False when it can't change: Name, which stays shown, or an index out of range.</returns>
    public bool SetVisible(int index, bool visible) {
        if (!CanChange(index)) {
            return false;
        }

        _items[index] = _items[index] with { IsVisible = visible };
        return true;
    }

    /// <summary>Moves the column at <paramref name="index"/> one place up, never above Name.</summary>
    /// <returns>Its index now, which is <paramref name="index"/> when it couldn't move.</returns>
    public int MoveUp(int index) => CanChange(index) && index > 1 ? Swap(index, index - 1) : index;

    /// <summary>Moves the column at <paramref name="index"/> one place down.</summary>
    /// <returns>Its index now, which is <paramref name="index"/> when it couldn't move.</returns>
    public int MoveDown(int index) => CanChange(index) && index < _items.Count - 1 ? Swap(index, index + 1) : index;

    /// <summary>Whether the column at <paramref name="index"/> may be hidden or moved: anything but Name.</summary>
    private bool CanChange(int index) =>
        index >= 0 && index < _items.Count && _items[index].Id != ColumnId.Name;

    private int Swap(int from, int to) {
        (_items[from], _items[to]) = (_items[to], _items[from]);
        return to;
    }
}
