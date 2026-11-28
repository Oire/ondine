namespace Oire.Ondine.Ui;

/// <summary>A row of the Columns dialog: a column and whether the list shows it.</summary>
internal sealed record ColumnChoice(ColumnId Id, bool IsVisible);
