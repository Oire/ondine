using System.ComponentModel;
using System.Runtime.InteropServices;
using Oire.Ondine.Utils;
using Serilog;
using WxKit;

namespace Oire.Ondine.Services;

/// <summary>
/// The global show/hide key, registered on a hidden message-only window of Ondine's own: wxKit binds
/// <c>RegisterHotKey</c> but not the event raised when the key is pressed, and offers no hook into a window's
/// procedure. The window is made on the GUI thread, so wxWidgets' message loop hands it its <c>WM_HOTKEY</c>.
/// </summary>
/// <remarks>
/// The window is one of Windows' own "Message" class, with its procedure replaced by one here, which the service
/// keeps alive in a field. Disposing of the service frees the key and destroys the window.
/// </remarks>
internal sealed class HotkeyService: IHotkeyRegistrar {
    private const int HotkeyId = 1;
    private const uint WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private const int GwlpWndProc = -4;
    private static readonly nint HwndMessage = -3;

    private static readonly ILogger Logger = Log.ForContext<HotkeyService>();

    // Kept in a field, so the garbage collector leaves the delegate Windows calls alone.
    private readonly WindowProcedure _procedure;
    private readonly nint _previousProcedure;
    private nint _window;

    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    /// <exception cref="Win32Exception">Windows couldn't make the window.</exception>
    public HotkeyService() {
        if (!Application.IsGuiThread) {
            throw new InvalidOperationException("The hotkey window has to be made on the GUI thread.");
        }

        _window = CreateWindowEx(0, "Message", "Ondine hotkey", 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
        if (_window == 0) {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The hotkey window couldn't be made.");
        }

        _procedure = OnMessage;
        _previousProcedure = SetWindowLongPtr(_window, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_procedure));
    }

    public event EventHandler? Pressed;

    public Hotkey? Current { get; private set; }

    /// <summary>The hidden window the key is registered on, for tests.</summary>
    internal nint WindowHandle => _window;

    public bool Register(Hotkey? hotkey) {
        ObjectDisposedException.ThrowIf(_window == 0, this);

        if (Current is not null) {
            _ = UnregisterHotKey(_window, HotkeyId);
            Current = null;
        }

        if (hotkey is null) {
            return true;
        }

        if (!RegisterHotKey(_window, HotkeyId, (uint)hotkey.Modifiers | ModNoRepeat, (uint)hotkey.VirtualKey)) {
            Logger.Warning(
                "Hotkey: {Hotkey} couldn't be registered: {Error}",
                hotkey,
                new Win32Exception(Marshal.GetLastPInvokeError()).Message
            );
            return false;
        }

        Current = hotkey;
        Logger.Information("Hotkey: {Hotkey} shows and hides Ondine", hotkey);
        return true;
    }

    /// <summary>Frees the key and destroys the window. On the GUI thread, like everything else here.</summary>
    public void Dispose() {
        if (_window == 0) {
            return;
        }

        if (Current is not null) {
            _ = UnregisterHotKey(_window, HotkeyId);
            Current = null;
        }

        _ = SetWindowLongPtr(_window, GwlpWndProc, _previousProcedure);
        _ = DestroyWindow(_window);
        _window = 0;
    }

    private nint OnMessage(nint window, uint message, nint wParam, nint lParam) {
        if (message == WmHotkey && wParam == HotkeyId) {
            // Nothing may escape into Windows' call.
            try {
                Pressed?.Invoke(this, EventArgs.Empty);
            } catch (Exception ex) {
                Logger.Error(ex, "Hotkey: handling the key failed");
            }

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

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
