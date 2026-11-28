namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Something wrong with where a control is or how big it is, as <see cref="LayoutInspector"/> finds it.
/// </summary>
/// <param name="Window">The window, as <see cref="WindowCatalog"/> names it.</param>
/// <param name="Control">The control, by its class and its label or accessible name.</param>
/// <param name="Problem">What's wrong, with the sizes: "is narrower than its text (80 of 96 pixels)".</param>
internal sealed record LayoutProblem(string Window, string Control, string Problem) {
    public override string ToString() => $"{Window}: {Control} {Problem}";
}
