namespace Oire.Ondine.Services;

/// <summary>
/// What <see cref="NotifyIconService"/> asks of Windows' shell: the notification icon itself and its popup menu.
/// Tests use a fake, so they neither put icons in the real system tray nor wait in a menu.
/// </summary>
internal interface ITrayShell {
    /// <summary>
    /// Puts the icon in the system tray (<c>NIM_ADD</c>), sending <paramref name="callbackMessage"/> to
    /// <paramref name="window"/> for what the user does with it; false when the shell refused it.
    /// </summary>
    bool Add(nint window, uint id, uint callbackMessage, nint icon, string tooltip);

    /// <summary>
    /// Asks for the shell's newest behavior (<c>NIM_SETVERSION</c>, <c>NOTIFYICON_VERSION_4</c>), which reports Enter,
    /// Space and the Applications key; false when the shell refused it.
    /// </summary>
    bool SetVersion(nint window, uint id);

    /// <summary>Changes the icon's picture and tooltip (<c>NIM_MODIFY</c>); false when there's no such icon.</summary>
    bool Modify(nint window, uint id, nint icon, string tooltip);

    /// <summary>Takes the icon out of the system tray (<c>NIM_DELETE</c>); false when there was none.</summary>
    bool Delete(nint window, uint id);

    /// <summary>
    /// Shows a popup menu of <paramref name="items"/> (null for a separator) at <paramref name="x"/>,
    /// <paramref name="y"/> on the screen, owned by <paramref name="window"/>, with the keyboard in it, until the
    /// user closes it. Returns the index of the item chosen, or -1.
    /// </summary>
    int ShowMenu(nint window, IReadOnlyList<string?> items, int x, int y, bool rightToLeft);
}
