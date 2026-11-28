namespace Oire.Ondine.Ui;

/// <summary>What the global show/hide key does, from the main window's state: plain logic.</summary>
internal static class WindowToggle {
    /// <summary>
    /// Shows the window when it's hidden, minimized or behind another; hides it when it's already in front: in the
    /// tray with close to tray on, otherwise on the taskbar.
    /// </summary>
    /// <param name="isVisible">Whether the window is shown, minimized or not.</param>
    /// <param name="isMinimized">Whether it's minimized.</param>
    /// <param name="isForeground">Whether it's the window in front, the one the keyboard goes to.</param>
    /// <param name="closeToTray">Whether closing it hides it in the tray.</param>
    public static WindowToggleAction Decide(bool isVisible, bool isMinimized, bool isForeground, bool closeToTray) =>
        !isVisible || isMinimized || !isForeground
            ? WindowToggleAction.Show
            : closeToTray ? WindowToggleAction.HideToTray : WindowToggleAction.Minimize;
}
