using System.ComponentModel;
using System.Runtime.InteropServices;
using Serilog;
using WxKit;

namespace Oire.Ondine.Services;

/// <summary>
/// Ondine's own notification icon, through <c>Shell_NotifyIcon</c> on a hidden window of its own, answering the
/// keyboard as well as the mouse: Enter, Space, a click or a double-click on the icon raise <see cref="Selected"/>;
/// the Applications key, Shift+F10 and a right-click raise <see cref="MenuRequested"/> once, at the icon.
/// </summary>
/// <remarks>
/// <para>
/// wxWidgets' <c>wxTaskBarIcon</c> asks for the shell's newer behavior only when it shows a balloon, and then ignores
/// what that behavior sends (<c>NIN_SELECT</c>, <c>NIN_KEYSELECT</c>, <c>WM_CONTEXTMENU</c>), so a keyboard user
/// couldn't use the icon (wxWidgets issue 16195). This asks for <c>NOTIFYICON_VERSION_4</c> after every add.
/// </para>
/// <para>
/// The window is a hidden top-level one, not message-only like <see cref="HotkeyService"/>'s: Windows broadcasts
/// <c>TaskbarCreated</c> when Explorer restarts, and a message-only window gets no broadcasts; and a popup menu's owner
/// has to come to the front, which a message-only window can't. It's made on the GUI thread, so wxWidgets' message
/// loop hands it its messages.
/// </para>
/// </remarks>
internal sealed class NotifyIconService: IDisposable {
    /// <summary>The message the shell sends the window about the icon: <c>WM_APP + 1</c>.</summary>
    internal const uint CallbackMessage = 0x8001;

    /// <summary>The icon's id; Ondine has one.</summary>
    internal const uint IconId = 1;

    internal const uint NinSelect = 0x0400;
    internal const uint NinKeySelect = 0x0401;
    internal const uint WmContextMenu = 0x007B;
    internal const uint WmLButtonDblClk = 0x0203;

    private const int GwlpWndProc = -4;
    private const uint WsPopup = 0x80000000;
    private const uint WsExToolWindow = 0x00000080;

    private static readonly ILogger Logger = Log.ForContext<NotifyIconService>();

    /// <summary>Every service with an icon in the tray, so a crash can take them out (<see cref="RemoveAll"/>).</summary>
    private static readonly List<NotifyIconService> Live = [];
    private static readonly Lock LiveLock = new();

    private readonly ITrayShell _shell;

    // Kept in a field, so the garbage collector leaves the delegate Windows calls alone.
    private readonly WindowProcedure _procedure;
    private readonly nint _previousProcedure;
    private readonly uint _taskbarCreated;
    private nint _window;
    private nint _icon;
    private string _tooltip = "";
    private bool _wanted;
    private bool _added;
    private bool _refusalLogged;

    /// <param name="shell">The shell calls; <see cref="WindowsTrayShell"/> outside tests.</param>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    /// <exception cref="Win32Exception">Windows couldn't make the window.</exception>
    public NotifyIconService(ITrayShell shell) {
        _shell = shell ?? throw new ArgumentNullException(nameof(shell));
        if (!Application.IsGuiThread) {
            throw new InvalidOperationException("The tray icon's window has to be made on the GUI thread.");
        }

        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        _window = CreateWindowEx(WsExToolWindow, "Static", "Ondine tray", WsPopup, 0, 0, 0, 0, 0, 0, 0, 0);
        if (_window == 0) {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The tray icon's window couldn't be made.");
        }

        _procedure = OnMessage;
        _previousProcedure = SetWindowLongPtr(_window, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_procedure));
    }

    /// <summary>Enter, Space, a click or a double-click on the icon. On the GUI thread.</summary>
    public event EventHandler? Selected;

    /// <summary>
    /// The Applications key, Shift+F10 or a right-click on the icon, with where its menu goes on the screen. On the GUI
    /// thread.
    /// </summary>
    public event EventHandler<Point>? MenuRequested;

    /// <summary>The hidden window the shell talks to.</summary>
    internal nint WindowHandle => _window;

    /// <summary>The message Windows broadcasts when Explorer, and so the system tray, starts again.</summary>
    internal uint TaskbarCreatedMessage => _taskbarCreated;

    /// <summary>Whether the icon is in the system tray now.</summary>
    public bool IsShown => _added;

    /// <summary>
    /// Puts the icon in the system tray with <paramref name="icon"/> and <paramref name="tooltip"/>, or changes them;
    /// false when the shell refused it (no system tray yet, say), in which case it's tried again when the system tray
    /// starts. The caller keeps <paramref name="icon"/> alive while it's shown.
    /// </summary>
    public bool Show(nint icon, string tooltip) {
        ObjectDisposedException.ThrowIf(_window == 0, this);
        ArgumentNullException.ThrowIfNull(tooltip);
        _icon = icon;
        _tooltip = tooltip;
        _wanted = true;

        if (_added && _shell.Modify(_window, IconId, icon, tooltip)) {
            return true;
        }

        // Not added yet, or the shell lost it without saying so: add it again.
        return Add();
    }

    /// <summary>
    /// Shows the icon's menu of <paramref name="items"/> (null for a separator) at <paramref name="at"/>, until the
    /// user closes it, and returns the index chosen, or -1.
    /// </summary>
    public int ShowMenu(IReadOnlyList<string?> items, Point at, bool rightToLeft) {
        ObjectDisposedException.ThrowIf(_window == 0, this);
        return _shell.ShowMenu(_window, items, at.X, at.Y, rightToLeft);
    }

    /// <summary>Takes the icon out of the system tray, and keeps it out.</summary>
    public void Remove() {
        _wanted = false;
        if (!_added) {
            return;
        }

        _added = false;
        lock (LiveLock) {
            Live.Remove(this);
        }

        if (!_shell.Delete(_window, IconId)) {
            Logger.Warning("Tray: the shell had no icon to take out");
        }
    }

    /// <summary>
    /// Takes every icon out of the system tray, from any thread: what <c>Program</c> does when Ondine crashes, so no
    /// dead icon is left behind until the mouse passes over it.
    /// </summary>
    public static void RemoveAll() {
        List<NotifyIconService> live;
        lock (LiveLock) {
            live = [.. Live];
            Live.Clear();
        }

        foreach (var service in live) {
            service._added = false;
            service._wanted = false;
            _ = service._shell.Delete(service._window, IconId);
        }
    }

    /// <summary>Takes the icon out and destroys the window. On the GUI thread.</summary>
    public void Dispose() {
        if (_window == 0) {
            return;
        }

        Remove();
        _ = SetWindowLongPtr(_window, GwlpWndProc, _previousProcedure);
        _ = DestroyWindow(_window);
        _window = 0;
    }

    /// <summary>
    /// What the window does with a message: the icon's events, and the system tray starting again. True when it was
    /// one of those.
    /// </summary>
    internal bool HandleMessage(uint message, nint wParam, nint lParam) {
        if (message == CallbackMessage) {
            // Version 4: the event in the low word of lParam, the icon's id in the high word, and where it happened
            // (the pointer, or the icon for the keyboard) in wParam.
            var notification = (uint)(lParam & 0xFFFF);
            switch (notification) {
                case NinSelect or NinKeySelect or WmLButtonDblClk:
                    Selected?.Invoke(this, EventArgs.Empty);
                    break;
                case WmContextMenu:
                    MenuRequested?.Invoke(this, new Point((short)(wParam & 0xFFFF), (short)((wParam >> 16) & 0xFFFF)));
                    break;
            }

            return true;
        }

        if (_taskbarCreated != 0 && message == _taskbarCreated) {
            // Explorer started again, with an empty system tray.
            _added = false;
            if (_wanted) {
                Logger.Information("Tray: the system tray started again; adding the icon back");
                _ = Add();
            }

            return true;
        }

        return false;
    }

    private bool Add() {
        _added = _shell.Add(_window, IconId, CallbackMessage, _icon, _tooltip);
        if (!_added) {
            // Once: the tooltip's timer tries again every two seconds until there is a system tray.
            if (!_refusalLogged) {
                Logger.Warning("Tray: the shell refused the icon");
                _refusalLogged = true;
            }

            return false;
        }

        _refusalLogged = false;

        lock (LiveLock) {
            if (!Live.Contains(this)) {
                Live.Add(this);
            }
        }

        // After every add: the newer behavior is what reports the keyboard.
        if (!_shell.SetVersion(_window, IconId)) {
            Logger.Warning("Tray: the shell refused version 4; the icon answers the mouse only");
        }

        return true;
    }

    private nint OnMessage(nint window, uint message, nint wParam, nint lParam) {
        // Nothing may escape into Windows' call.
        try {
            if (HandleMessage(message, wParam, lParam)) {
                return 0;
            }
        } catch (Exception ex) {
            Logger.Error(ex, "Tray: handling message {Message} failed", message);
            return 0;
        }

        return CallWindowProc(_previousProcedure, window, message, wParam, lParam);
    }

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, ExactSpelling = true,
        SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CreateWindowEx(uint extendedStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CallWindowProc(nint procedure, nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint RegisterWindowMessage(string message);
}
