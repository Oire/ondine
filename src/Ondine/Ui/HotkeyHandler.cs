using Oire.Ondine.Services;
using Oire.Ondine.Utils;
using Serilog;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// Connects the global show/hide key to the main window: registers the key the settings name, says so when another
/// program has it, and shows or hides the window (<see cref="MainWindowHost.Current"/>) when it's pressed, as
/// <see cref="WindowToggle"/> decides.
/// </summary>
internal sealed class HotkeyHandler: IDisposable {
    private static readonly ILogger Logger = Log.ForContext<HotkeyHandler>();

    private readonly IHotkeyRegistrar _registrar;
    private readonly MainWindowHost _host;
    private readonly Func<bool> _closeToTray;
    private bool _disposed;

    /// <param name="registrar">Registers the key with Windows; the handler disposes of it.</param>
    /// <param name="host">The main window's host.</param>
    /// <param name="closeToTray">Whether hiding goes to the tray rather than the taskbar.</param>
    public HotkeyHandler(IHotkeyRegistrar registrar, MainWindowHost host, Func<bool> closeToTray) {
        _registrar = registrar ?? throw new ArgumentNullException(nameof(registrar));
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _closeToTray = closeToTray ?? throw new ArgumentNullException(nameof(closeToTray));
        _registrar.Pressed += OnPressed;
    }

    /// <summary>Whether a window is in front; tests replace it, since only real input moves the foreground.</summary>
    internal Func<MainWindow, bool> IsInFront { get; set; } = static window => window.IsInFront;

    /// <summary>
    /// Whether another program had the key the last <see cref="Apply"/> named, so it isn't in force though the settings
    /// name it: the Settings dialog tries it again, even unchanged.
    /// </summary>
    public bool LastApplyFailed { get; private set; }

    /// <summary>
    /// Registers the key <paramref name="setting"/> names, such as "Ctrl+Alt+Shift+O", in place of the one before;
    /// empty for none. A key another program has is announced in the main window: "Ctrl+Alt+Shift+O is taken by
    /// another program", unless <paramref name="announce"/> is false: the Settings dialog says so itself.
    /// </summary>
    /// <returns>False when the key couldn't be registered, or the setting isn't a key Ondine can register.</returns>
    public bool Apply(string? setting, bool announce = true) {
        ObjectDisposedException.ThrowIf(_disposed, this);
        LastApplyFailed = false;

        if (!Hotkey.TryParse(setting, out var hotkey)) {
            Logger.Warning("Hotkey: the setting {Setting} isn't a key combination, so no key is registered", setting);
            _registrar.Register(null);
            return false;
        }

        if (_registrar.Register(hotkey)) {
            return true;
        }

        LastApplyFailed = true;
        if (announce) {
            _host.Current?.Announcer.Announce(TakenMessage(hotkey!), AnnouncementPriority.Medium);
        }

        return false;
    }

    /// <summary>"Ctrl+Alt+Shift+O is taken by another program".</summary>
    internal static string TakenMessage(Hotkey hotkey) {
        ArgumentNullException.ThrowIfNull(hotkey);
        return _("{0} is taken by another program.", hotkey.ToString());
    }

    /// <summary>Frees the key; on the GUI thread, before the event loop ends.</summary>
    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _registrar.Pressed -= OnPressed;
        _registrar.Dispose();
    }

    /// <summary>What the key does to the window now; on the GUI thread, where the key arrives.</summary>
    internal void Toggle() {
        if (_host.Current is not { } window) {
            return;
        }

        var action = WindowToggle.Decide(window.IsShown, window.IsMinimized, IsInFront(window), _closeToTray());
        switch (action) {
            case WindowToggleAction.Show:
                window.ShowAndFocus();
                break;
            case WindowToggleAction.HideToTray:
                window.Hide();
                break;
            default:
                window.IsMinimized = true;
                break;
        }
    }

    private void OnPressed(object? sender, EventArgs e) => Toggle();
}
