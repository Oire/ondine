namespace Oire.Ondine.Ui;

/// <summary>What the show/hide key does to the main window.</summary>
internal enum WindowToggleAction {
    /// <summary>Shows it, restores it and brings it to the front, with the focus in the list.</summary>
    Show,

    /// <summary>Hides it in the tray.</summary>
    HideToTray,

    /// <summary>Minimizes it to the taskbar.</summary>
    Minimize,
}
