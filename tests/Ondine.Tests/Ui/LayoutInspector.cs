using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Checks a shown window's layout the way a sighted reviewer would glance at it: no two controls on top of each
/// other, nothing reaching outside the window or the panel it's on, no label, button or check box cut short of its
/// text, and no control with no width or height. Only visible controls count, so of a notebook only the chosen page.
/// </summary>
internal static class LayoutInspector {
    /// <summary>
    /// How far two controls may overlap, or one reach past its parent, for borders drawn on the same line.
    /// </summary>
    private const int Tolerance = 1;

    /// <summary>Every problem in <paramref name="window"/>'s layout, named after <paramref name="name"/>.</summary>
    public static IReadOnlyList<LayoutProblem> Inspect(Window window, string name) {
        ArgumentNullException.ThrowIfNull(window);
        List<LayoutProblem> problems = [];
        InspectChildren(window, name, problems);
        return problems;
    }

    private static void InspectChildren(Window parent, string name, List<LayoutProblem> problems) {
        var children = WindowTree.VisibleChildren(parent).ToList();
        var client = parent.ClientSize;

        foreach (var child in children) {
            var rect = child.Rect;
            if (rect.Width <= 0 || rect.Height <= 0) {
                problems.Add(Problem(name, child, $"has no size ({rect.Width} by {rect.Height} pixels)"));
                continue;
            }

            // A frame's status bar sits below its client area, which wxWidgets leaves the status bar out of.
            var bottom = client.Height + (child is StatusBar && parent is Frame ? rect.Height : 0);
            if (rect.X < -Tolerance || rect.Y < -Tolerance
                || rect.X + rect.Width > client.Width + Tolerance || rect.Y + rect.Height > bottom + Tolerance) {
                problems.Add(Problem(name, child, $"reaches outside {WindowTree.Describe(parent)} "
                    + $"({Format(rect)} in {client.Width} by {bottom} pixels)"));
            }

            if (child is StaticText or Button or CheckBox or RadioButton) {
                var best = child.BestSize;
                if (rect.Width < best.Width) {
                    problems.Add(Problem(name, child,
                        $"is narrower than its text ({rect.Width} of {best.Width} pixels)"));
                }

                if (rect.Height < best.Height) {
                    problems.Add(Problem(name, child,
                        $"is shorter than its text ({rect.Height} of {best.Height} pixels)"));
                }
            }

            InspectChildren(child, name, problems);
        }

        for (var first = 0; first < children.Count; first++) {
            for (var second = first + 1; second < children.Count; second++) {
                var a = children[first].Rect;
                var b = children[second].Rect;
                var width = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
                var height = Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y);
                if (width > Tolerance && height > Tolerance) {
                    problems.Add(Problem(name, children[first],
                        $"overlaps {WindowTree.Describe(children[second])} ({Format(a)} and {Format(b)})"));
                }
            }
        }
    }

    /// <summary>A rectangle in a few words: "at 8, 40, 120 by 23".</summary>
    private static string Format(Rect rect) => $"at {rect.X}, {rect.Y}, {rect.Width} by {rect.Height}";

    private static LayoutProblem Problem(string name, Window control, string problem) =>
        new(name, WindowTree.Describe(control), problem);
}
