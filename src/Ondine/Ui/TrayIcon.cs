using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Serilog;
using WxKit;
using static WxKit.Gettext;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>
/// Ondine's icon in the system tray: a menu (Show, Pause all, Resume all, Exit), a tooltip that says what
/// Ondine is doing, and Enter, Space, a click or a double-click that show the window. It applies close to tray: with it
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
    private readonly Func<bool> _closeToTray;
    private readonly INotificationSink? _toasts;
    private readonly NotifyIconService _icon;
    private readonly Bitmap _picture;
    private readonly nint _nativePicture;
    private readonly Timer _timer = new();
    private readonly List<(string? Label, Action? Action)> _items = [];
    private bool _disposed;

    /// <param name="host">The main window's host.</param>
    /// <param name="torrents">The torrents, for the tooltip and the menu's Pause all and Resume all.</param>
    /// <param name="killSwitch">The kill switch, for the tooltip.</param>
    /// <param name="closeToTray">
    /// Whether closing the main window hides it in the tray, read from the settings each time it's asked.
    /// </param>
    /// <param name="shell">The shell calls; null for Windows' own. Tests pass a fake.</param>
    /// <param name="toasts">
    /// Where the menu's Pause all and Resume all say what they did while the main window isn't in front, since a
    /// window in the background isn't heard; null says it only in the window.
    /// </param>
    public TrayIcon(MainWindowHost host, ITorrentService torrents, IKillSwitchState killSwitch, Func<bool> closeToTray,
        ITrayShell? shell = null, INotificationSink? toasts = null) {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        _closeToTray = closeToTray ?? throw new ArgumentNullException(nameof(closeToTray));
        _toasts = toasts;

        // A placeholder until Ondine has an icon of its own.
        _picture = ArtProvider.GetBitmap(ArtId.GoDown, ArtClient.Other, new Size(16, 16)) ?? new Bitmap(16, 16);
        _nativePicture = NativeIcon.From(_picture);
        _icon = new NotifyIconService(shell ?? new WindowsTrayShell());

        _host.HideOnClose = () => !_disposed && _closeToTray();
        _host.Exiting += OnExiting;
        RebuildMenu();
        _icon.Selected += (_, _) => ShowWindow();
        _icon.MenuRequested += (_, at) => ShowMenu(at);
        _killSwitch.StateChanged += OnKillSwitchChanged;
        _timer.Tick += (_, _) => UpdateTooltip();
        UpdateTooltip();
        _timer.Start(TooltipInterval);
    }

    /// <summary>
    /// Whether closing the main window hides it in the tray instead of exiting, as the settings say now.
    /// </summary>
    public bool CloseToTray => _closeToTray();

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

    /// <summary>The menu's Pause all, which says what it did as the window's own does.</summary>
    internal Task PauseAllAsync() => ReportAsync(static window => window.PauseAllAsync());

    /// <summary>The menu's Resume all, which says what it did as the window's own does.</summary>
    internal Task ResumeAllAsync() => ReportAsync(static window => window.ResumeAllAsync());

    /// <summary>
    /// Runs one of the window's actions. The window announces what it did; while it isn't in front, which is nearly
    /// always so when the tray's menu was used, screen readers don't speak it, so it's also shown as a notification.
    /// </summary>
    private async Task ReportAsync(Func<MainWindow, Task> action) {
        if (_host.Current is not { } window) {
            return;
        }

        if (_toasts is null || window.IsInFront) {
            await action(window).ConfigureAwait(true);
            return;
        }

        string? said = null;
        void OnAnnounced(object? sender, string message) => said = message;
        window.Announcer.Announced += OnAnnounced;
        try {
            await action(window).ConfigureAwait(true);
        } finally {
            window.Announcer.Announced -= OnAnnounced;
        }

        if (said is not null && !_disposed) {
            _toasts.Show(App.Name, said, MessageIcon.Information);
        }
    }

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
    private void OnKillSwitchChanged(object? sender, EventArgs e) => GuiThread.Post(UpdateTooltip);
}
