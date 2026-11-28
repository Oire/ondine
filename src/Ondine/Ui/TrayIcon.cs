using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Serilog;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// Ondine's icon in the system tray: a menu (Show, Pause all, Resume all, Exit), a tooltip that says what
/// Ondine is doing, and Enter, Space, a click or a double-click that show the window. It owns close to tray: with it
/// on, closing the main window hides it here instead of exiting. File, then Exit, and the menu's Exit always exit.
/// </summary>
/// <remarks>
/// The icon is Ondine's own (<see cref="NotifyIconService"/>), not wxWidgets' <c>TaskBarIcon</c>, which ignores the
/// keyboard: here the Applications key and Shift+F10 open the menu, at the icon, with the keyboard in it. The icon
/// goes when the main window really closes (<see cref="MainWindowHost.Exiting"/>). Everything here asks the host for
/// the current window, so a window rebuilt for a language change is the one shown.
/// </remarks>
internal sealed class TrayIcon: IDisposable {
    /// <summary>How often the tooltip is brought up to date.</summary>
    public static readonly TimeSpan TooltipInterval = TimeSpan.FromSeconds(2);

    private static readonly ILogger Logger = Log.ForContext<TrayIcon>();

    private readonly MainWindowHost _host;
    private readonly ITorrentService _torrents;
    private readonly IKillSwitchState _killSwitch;
    private readonly NotifyIconService _icon;
    private readonly Bitmap _picture;
    private readonly nint _nativePicture;
    private readonly Timer _timer = new();
    private readonly List<(string? Label, Action? Action)> _items = [];
    private bool _disposed;

    /// <param name="host">The main window's host.</param>
    /// <param name="torrents">The torrents, for the tooltip and the menu's Pause all and Resume all.</param>
    /// <param name="killSwitch">The kill switch, for the tooltip.</param>
    /// <param name="closeToTray">Whether closing the main window hides it in the tray.</param>
    /// <param name="shell">The shell calls; null for Windows' own. Tests pass a fake.</param>
    public TrayIcon(MainWindowHost host, ITorrentService torrents, IKillSwitchState killSwitch, bool closeToTray,
        ITrayShell? shell = null) {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        CloseToTray = closeToTray;

        // A placeholder until Ondine has an icon of its own.
        _picture = ArtProvider.GetBitmap(ArtId.GoDown, ArtClient.Other, new Size(16, 16)) ?? new Bitmap(16, 16);
        _nativePicture = NativeIcon.From(_picture);
        _icon = new NotifyIconService(shell ?? new WindowsTrayShell());

        _host.HideOnClose = () => !_disposed && CloseToTray;
        _host.Exiting += OnExiting;
        RebuildMenu();
        _icon.Selected += (_, _) => ShowWindow();
        _icon.MenuRequested += (_, at) => ShowMenu(at);
        _killSwitch.StateChanged += OnKillSwitchChanged;
        _timer.Tick += (_, _) => UpdateTooltip();
        UpdateTooltip();
        _timer.Start(TooltipInterval);
    }

    /// <summary>Whether closing the main window hides it in the tray instead of exiting.</summary>
    public bool CloseToTray { get; private set; }

    /// <summary>The tooltip shown now.</summary>
    public string Tooltip { get; private set; } = String.Empty;

    /// <summary>The menu's items, for the mnemonic tests.</summary>
    internal MenuLevel MenuLevel =>
        new("Tray menu", [.. _items.Where(static item => item.Label is not null).Select(static item => item.Label!)]);

    /// <summary>The menu as the shell shows it: each item's label, null for the separator.</summary>
    internal IReadOnlyList<string?> MenuLabels => [.. _items.Select(static item => item.Label)];

    /// <summary>Whether the icon was disposed of, by itself on exit or by its owner.</summary>
    internal bool IsDisposed => _disposed;

    /// <summary>The notification icon, for tests.</summary>
    internal NotifyIconService Icon => _icon;

    /// <summary>What Settings calls when close to tray changes.</summary>
    public void SetCloseToTray(bool closeToTray) => CloseToTray = closeToTray;

    /// <summary>
    /// Makes the menu again, in the interface language now in force; what Settings calls after a language change.
    /// </summary>
    public void RebuildMenu() {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _items.Clear();
        // TRANSLATORS: The tray icon's menu. Its mnemonics (the letters after &) must differ from each other.
        _items.Add((_("&Show Ondine"), ShowWindow));
        _items.Add((_("&Pause all"), async () => await PauseAllAsync().ConfigureAwait(true)));
        _items.Add((_("&Resume all"), async () => await ResumeAllAsync().ConfigureAwait(true)));
        _items.Add((null, null));
        _items.Add((_("E&xit"), Exit));
    }

    /// <summary>
    /// The Applications key, Shift+F10 or a right-click on the icon: the menu at <paramref name="at"/>, then what the
    /// user chose in it, once the menu has closed.
    /// </summary>
    internal void ShowMenu(Point at) {
        if (_disposed) {
            return;
        }

        var rightToLeft = Application.LayoutDirection == LayoutDirection.RightToLeft;
        var chosen = _icon.ShowMenu(MenuLabels, at, rightToLeft);
        if (chosen >= 0 && chosen < _items.Count && _items[chosen].Action is { } action) {
            // Outside the icon's window procedure, which Exit would destroy.
            Application.Post(action);
        }
    }

    /// <summary>
    /// The menu's Show, and Enter, Space, a click or a double-click on the icon: the main window in front, with the
    /// focus in the list.
    /// </summary>
    internal void ShowWindow() => _host.Current?.ShowAndFocus();

    /// <summary>The menu's Pause all, which the window announces as its own does.</summary>
    internal Task PauseAllAsync() => _host.Current?.PauseAllAsync() ?? Task.CompletedTask;

    /// <summary>The menu's Resume all, which the window announces as its own does.</summary>
    internal Task ResumeAllAsync() => _host.Current?.ResumeAllAsync() ?? Task.CompletedTask;

    /// <summary>The menu's Exit: closes the main window and Ondine, close to tray or not.</summary>
    internal void Exit() {
        if (_host.Current is { } window) {
            window.Exit();
        } else {
            Dispose();
        }
    }

    /// <summary>Takes the icon out of the tray and frees it. On the GUI thread.</summary>
    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _host.Exiting -= OnExiting;
        _killSwitch.StateChanged -= OnKillSwitchChanged;
        _timer.Dispose();
        _icon.Dispose();
        NativeIcon.Destroy(_nativePicture);
        _picture.Dispose();
    }

    /// <summary>Brings the tooltip up to date, changing the icon only when the text changed.</summary>
    internal void UpdateTooltip() {
        if (_disposed) {
            return;
        }

        var tooltip = TrayTooltip.Text(_killSwitch.State, _torrents.GetSnapshot());
        if (tooltip == Tooltip && _icon.IsShown) {
            return;
        }

        Tooltip = tooltip;
        if (!_icon.Show(_nativePicture, tooltip)) {
            Logger.Debug("Tray: the icon isn't in the system tray yet");
        }
    }

    private void OnExiting(object? sender, EventArgs e) => Dispose();

    // Raised on a thread-pool thread.
    private void OnKillSwitchChanged(object? sender, EventArgs e) {
        try {
            Application.Post(UpdateTooltip);
        } catch (InvalidOperationException) {
            // No application is running any more.
        }
    }
}
