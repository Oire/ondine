using System.Runtime.InteropServices;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Sends a window the messages Windows sends it when the user acts, so a test goes through wxWidgets' own handling
/// of them: a menu command, a button click, a key, or the context menu key.
/// </summary>
internal static class WindowMessages {
    private const uint WmCommand = 0x0111;
    private const uint WmContextMenu = 0x007B;
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const ushort BnClicked = 0;

    /// <summary>The virtual-key code of Enter.</summary>
    public const int Enter = 0x0D;

    /// <summary>
    /// What Windows sends a frame when the user chooses the menu item with <paramref name="id"/>: the id in the low
    /// word (wxWidgets' own ids are negative, so only its 16 bits), and 0, a menu, in the high word.
    /// </summary>
    public static void ChooseMenuItem(nint frame, int id) => SendMessage(frame, WmCommand, (ushort)id, 0);

    /// <summary>
    /// What Windows sends a window for the context menu key or Shift+F10: no mouse position, written as -1.
    /// </summary>
    public static void PressContextMenuKey(nint window) => SendMessage(window, WmContextMenu, window, -1);

    /// <summary>
    /// What a button sends its parent when it's clicked: its id and BN_CLICKED, with the button's own window, which
    /// wxWidgets uses to find the button.
    /// </summary>
    public static void ClickButton(nint parent, int id, nint button) =>
        SendMessage(parent, WmCommand, (nint)(((uint)BnClicked << 16) | (ushort)id), button);

    /// <summary>
    /// What Windows sends the focused window for a key press with no modifier, down then up; the window's own
    /// handling of it runs, but not wxWidgets' keyboard hook, which only real input reaches.
    /// </summary>
    public static void PressKey(nint window, int virtualKey) {
        SendMessage(window, WmKeyDown, virtualKey, 1);
        SendMessage(window, WmKeyUp, virtualKey, unchecked((nint)0xC0000001));
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
