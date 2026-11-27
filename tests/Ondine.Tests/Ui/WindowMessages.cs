using System.Runtime.InteropServices;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Sends a window the messages Windows sends it when the user acts, so a test goes through wxWidgets' own handling
/// of them: a menu command, or the context menu key.
/// </summary>
internal static class WindowMessages {
    private const uint WmCommand = 0x0111;
    private const uint WmContextMenu = 0x007B;

    /// <summary>
    /// What Windows sends a frame when the user chooses the menu item with <paramref name="id"/>: the id in the low
    /// word (wxWidgets' own ids are negative, so only its 16 bits), and 0, a menu, in the high word.
    /// </summary>
    public static void ChooseMenuItem(nint frame, int id) => SendMessage(frame, WmCommand, (ushort)id, 0);

    /// <summary>
    /// What Windows sends a window for the context menu key or Shift+F10: no mouse position, written as -1.
    /// </summary>
    public static void PressContextMenuKey(nint window) => SendMessage(window, WmContextMenu, window, -1);

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
