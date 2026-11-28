namespace Oire.Ondine.Ui;

/// <summary>Which rows of the torrent list have the focus and the selection, by index.</summary>
/// <param name="Focused">The focused row, or -1 for none.</param>
/// <param name="Selected">The selected rows, in ascending order.</param>
internal sealed record ListSelection(int Focused, IReadOnlyList<int> Selected) {
    /// <summary>No row focused and none selected.</summary>
    public static ListSelection None { get; } = new(-1, []);
}
