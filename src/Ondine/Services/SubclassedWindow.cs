using System.ComponentModel;
using System.Runtime.InteropServices;
using Serilog;
using WxKit;

namespace Oire.Ondine.Services;

/// <summary>
/// A hidden window of one of Windows' own classes, with its procedure replaced by one that hands each message to
/// <c>handle</c> first: what <see cref="HotkeyService"/> and <see cref="NotifyIconService"/> receive their messages on,
/// since wxKit offers no hook into a window's procedure. Made on the GUI thread, so wxWidgets' message loop hands it
/// its messages. Disposing of it puts the old procedure back and destroys the window.
/// </summary>
internal sealed class SubclassedWindow: IDisposable {
    private const int GwlpWndProc = -4;

    private static readonly ILogger Logger = Log.ForContext<SubclassedWindow>();

    private readonly Func<uint, nint, nint, bool> _handle;
    private readonly string _name;

    // Kept in a field, so the garbage collector leaves the delegate Windows calls alone.
    private readonly WindowProcedure _procedure;
    private readonly nint _previousProcedure;
    private nint _window;

    /// <param name="className">One of Windows' own classes, such as "Message" or "Static".</param>
    /// <param name="name">The window's name, which also names it in the log.</param>
    /// <param name="style">The window style.</param>
    /// <param name="extendedStyle">The extended window style.</param>
    /// <param name="parent">
    /// The parent: <c>HWND_MESSAGE</c> (-3) for a message-only window, 0 for a top-level one.
    /// </param>
    /// <param name="handle">
    /// Called with each message, its wParam and its lParam; true when it handled the message, which then goes no
    /// further. Nothing it throws escapes into Windows' call: it's logged, and the message counts as handled.
    /// </param>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    /// <exception cref="Win32Exception">Windows couldn't make the window.</exception>
    public SubclassedWindow(string className, string name, uint style, uint extendedStyle, nint parent,
        Func<uint, nint, nint, bool> handle) {
        ArgumentException.ThrowIfNullOrEmpty(className);
        ArgumentException.ThrowIfNullOrEmpty(name);
        _handle = handle ?? throw new ArgumentNullException(nameof(handle));
        _name = name;
        if (!Application.IsGuiThread) {
            throw new InvalidOperationException($"The window \"{name}\" has to be made on the GUI thread.");
        }

        _window = CreateWindowEx(extendedStyle, className, name, style, 0, 0, 0, 0, parent, 0, 0, 0);
        if (_window == 0) {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"The window \"{name}\" couldn't be made.");
        }

        _procedure = OnMessage;
        _previousProcedure = SetWindowLongPtr(_window, GwlpWndProc, Marshal.GetFunctionPointerForDelegate(_procedure));
    }

    /// <summary>The window, or 0 once it's destroyed.</summary>
    public nint Handle => _window;

    /// <summary>Puts the old procedure back and destroys the window. On the GUI thread.</summary>
    public void Dispose() {
        if (_window == 0) {
            return;
        }

        _ = SetWindowLongPtr(_window, GwlpWndProc, _previousProcedure);
        _ = DestroyWindow(_window);
        _window = 0;
    }

    private nint OnMessage(nint window, uint message, nint wParam, nint lParam) {
        // Nothing may escape into Windows' call.
        try {
            if (_handle(message, wParam, lParam)) {
                return 0;
            }
        } catch (Exception ex) {
            Logger.Error(ex, "Handling message {Message} on the window {Window} failed", message, _name);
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
}
