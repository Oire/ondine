using System.ComponentModel;
using System.Runtime.InteropServices;
using Oire.Ondine.Utils;
using Serilog;

namespace Oire.Ondine.Services;

/// <summary>
/// The global show/hide key, registered on a hidden message-only window of Ondine's own: wxKit binds
/// <c>RegisterHotKey</c> but not the event raised when the key is pressed, and offers no hook into a window's
/// procedure. The window is made on the GUI thread, so wxWidgets' message loop hands it its <c>WM_HOTKEY</c>.
/// </summary>
/// <remarks>
/// The window is a <see cref="SubclassedWindow"/> of Windows' own "Message" class. Disposing of the service frees the
/// key and destroys the window.
/// </remarks>
internal sealed class HotkeyService: IHotkeyRegistrar {
    private const int HotkeyId = 1;
    private const uint WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;
    private static readonly nint HwndMessage = -3;

    private static readonly ILogger Logger = Log.ForContext<HotkeyService>();

    private readonly SubclassedWindow _hidden;
    private nint _window;

    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    /// <exception cref="Win32Exception">Windows couldn't make the window.</exception>
    public HotkeyService() {
        _hidden = new SubclassedWindow("Message", "Ondine hotkey", 0, 0, HwndMessage, HandleMessage);
        _window = _hidden.Handle;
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

        _hidden.Dispose();
        _window = 0;
    }

    private bool HandleMessage(uint message, nint wParam, nint lParam) {
        if (message != WmHotkey || wParam != HotkeyId) {
            return false;
        }

        Pressed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
