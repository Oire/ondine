using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// The controls of a window as the user meets them: the visible ones, a notebook's chosen page only, and what
/// each is called in a test message.
/// </summary>
internal static class WindowTree {
    /// <summary>
    /// Every visible window inside <paramref name="parent"/>, depth first, in the order they were made. A hidden
    /// window is left out with everything in it, so of a notebook only the chosen page is there. Live regions are
    /// left out too: they're empty labels outside every sizer, which show nothing.
    /// </summary>
    public static IEnumerable<Window> Visible(Window parent) {
        ArgumentNullException.ThrowIfNull(parent);
        foreach (var child in VisibleChildren(parent)) {
            yield return child;
            foreach (var descendant in Visible(child)) {
                yield return descendant;
            }
        }
    }

    /// <summary>The visible children of <paramref name="parent"/>, live regions left out.</summary>
    public static IEnumerable<Window> VisibleChildren(Window parent) {
        ArgumentNullException.ThrowIfNull(parent);
        return parent.Children.Where(static child => child is not LiveRegion && child.IsShown);
    }

    /// <summary>Whether <paramref name="window"/>'s label is a caption, which may carry a mnemonic.</summary>
    public static bool HasCaption(Window window) =>
        window is StaticText or Button or CheckBox or RadioButton or StaticBox;

    /// <summary>
    /// Whether <paramref name="window"/> is one of wxWidgets' stock buttons (OK, Cancel, Apply, Close), whose label
    /// wxWidgets writes, in the interface language, and on Windows with no mnemonic except Apply's.
    /// </summary>
    public static bool IsStockButton(Window window) =>
        window is Button && window.Id is StandardId.Ok or StandardId.Cancel or StandardId.Apply or StandardId.Close;

    /// <summary>A control as a test message names it: its class, and its label or accessible name.</summary>
    public static string Describe(Window window) {
        ArgumentNullException.ThrowIfNull(window);
        var name = HasCaption(window) ? window.Label : AccessibilityInfo.Of(window).Name;
        return String.IsNullOrEmpty(name) ? window.GetType().Name : $"{window.GetType().Name} \"{name}\"";
    }
}
