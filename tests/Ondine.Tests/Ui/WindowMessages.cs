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
    private const uint WmChar = 0x0102;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmLButtonDblClk = 0x0203;
    private const nint MkLButton = 0x0001;
    private const ushort BnClicked = 0;
    private const ushort CbnSelEndOk = 9;

    /// <summary>The virtual-key code of Tab.</summary>
    public const int Tab = 0x09;

    /// <summary>The virtual-key code of the Down arrow.</summary>
    public const int Down = 0x28;

    /// <summary>The virtual-key code of Enter.</summary>
    public const int Enter = 0x0D;

    /// <summary>The virtual-key code of Space.</summary>
    public const int Space = 0x20;

    /// <summary>The virtual-key code of Escape.</summary>
    public const int Escape = 0x1B;

    /// <summary>The virtual-key code of F1.</summary>
    public const int F1 = 0x70;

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
    /// What a choice sends its parent when the user picks another item in it: its id and CBN_SELENDOK, with the
    /// choice's own window, which is what wxWidgets acts on. Set the choice's selection first; wxWidgets reads it
    /// from the control.
    /// </summary>
    public static void ChangeChoice(nint parent, int id, nint choice) =>
        SendMessage(parent, WmCommand, (nint)(((uint)CbnSelEndOk << 16) | (ushort)id), choice);

    /// <summary>
    /// What Windows sends the focused window for a key press with no modifier, down then up; the window's own
    /// handling of it runs, but not wxWidgets' keyboard hook, which only real input reaches.
    /// </summary>
    public static void PressKey(nint window, int virtualKey) {
        SendMessage(window, WmKeyDown, virtualKey, 1);
        SendMessage(window, WmKeyUp, virtualKey, unchecked((nint)0xC0000001));
    }

    /// <summary>
    /// Posts a key press to <paramref name="window"/>, as a real key arrives: through the message loop, whose
    /// handling of Escape (wxWidgets' CharHook for it, and so a dialog's Cancel) runs as it would for the user.
    /// </summary>
    public static void PostKeyDown(nint window, int virtualKey) => PostMessage(window, WmKeyDown, virtualKey, 1);

    /// <summary>
    /// Like <see cref="PressKey"/>, with the character Windows makes of the key in between, as it does for real
    /// typing: Space and its <c>WM_CHAR</c>.
    /// </summary>
    public static void TypeSpace(nint window) {
        SendMessage(window, WmKeyDown, Space, 1);
        SendMessage(window, WmChar, ' ', 1);
        SendMessage(window, WmKeyUp, Space, unchecked((nint)0xC0000001));
    }

    /// <summary>
    /// What Windows sends a window for a double-click at <paramref name="x"/>, <paramref name="y"/> in its client
    /// coordinates: down, up, then the double-click and up again.
    /// </summary>
    /// <remarks>
    /// Each button up is posted before its button down is sent: a list view waits for it in a loop of its own,
    /// reading the message queue to tell a click from a drag, and would wait for ever for one sent afterwards.
    /// </remarks>
    public static void DoubleClick(nint window, int x, int y) {
        var position = (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF));
        PostMessage(window, WmLButtonUp, 0, position);
        SendMessage(window, WmLButtonDown, MkLButton, position);
        PostMessage(window, WmLButtonUp, 0, position);
        SendMessage(window, WmLButtonDblClk, MkLButton, position);
    }

    /// <summary>
    /// The modifiers held on the real keyboard right now: Ctrl, Alt, Shift, Windows. wxWidgets reads them from the
    /// keyboard's state, not from the message, so they reach every key a test sends.
    /// </summary>
    public static IReadOnlyList<string> HeldModifiers() {
        (int Key, string Name)[] modifiers = [(0x11, "Ctrl"), (0x12, "Alt"), (0x10, "Shift"), (0x5B, "Windows"),
            (0x5C, "Windows")];
        return [.. modifiers.Where(static modifier => (GetAsyncKeyState(modifier.Key) & 0x8000) != 0)
            .Select(static modifier => modifier.Name).Distinct()];
    }

    /// <summary>Sends <paramref name="window"/> any message, as Windows or the shell would, and returns its answer.</summary>
    public static nint Send(nint window, uint message, nint wParam, nint lParam) =>
        SendMessage(window, message, wParam, lParam);

    /// <summary>Whether <paramref name="window"/> is still a window.</summary>
    public static bool Exists(nint window) => IsWindow(window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint window);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
