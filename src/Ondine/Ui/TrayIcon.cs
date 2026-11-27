using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// Ondine's icon in the notification area: a menu (Show, Pause all, Resume all, Exit), a tooltip that says what
/// Ondine is doing, and a double-click that shows the window. It owns close to tray: with it on, closing the main
/// window hides it here instead of exiting. File, then Exit, and the menu's Exit always exit.
/// </summary>
/// <remarks>
/// wxWidgets keeps the application running while a tray icon exists, so the icon goes when the main window
/// really closes (<see cref="MainWindowHost.Exiting"/>). Everything here asks the host for the current window, so
/// a window rebuilt for a language change is the one shown. The icon's own window takes only mouse messages, so
/// reaching it from the keyboard (Windows+B) has to be checked by hand.
/// </remarks>
internal sealed class TrayIcon: IDisposable {
    /// <summary>How often the tooltip is brought up to date.</summary>
    public static readonly TimeSpan TooltipInterval = TimeSpan.FromSeconds(2);

    private readonly MainWindowHost _host;
    private readonly ITorrentService _torrents;
    private readonly IKillSwitchState _killSwitch;
    private readonly TaskBarIcon _icon = new();
    private readonly Bitmap _picture;
    private readonly Timer _timer = new();
    private readonly List<MenuItem> _items = [];
    private bool _disposed;

    /// <param name="host">The main window's host.</param>
    /// <param name="torrents">The torrents, for the tooltip and the menu's Pause all and Resume all.</param>
    /// <param name="killSwitch">The kill switch, for the tooltip.</param>
    /// <param name="closeToTray">Whether closing the main window hides it in the tray.</param>
    public TrayIcon(MainWindowHost host, ITorrentService torrents, IKillSwitchState killSwitch, bool closeToTray) {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        CloseToTray = closeToTray;

        // A placeholder until Ondine has an icon of its own.
        _picture = ArtProvider.GetBitmap(ArtId.GoDown, ArtClient.Other, new Size(16, 16)) ?? new Bitmap(16, 16);

        _host.HideOnClose = () => !_disposed && CloseToTray;
        _host.Exiting += OnExiting;
        RebuildMenu();
        _icon.LeftDoubleClick += (_, _) => ShowWindow();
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
    internal MenuLevel MenuLevel => new("Tray menu", [.. _items.Select(static item => item.Label)]);

    /// <summary>Whether the icon was disposed of, by itself on exit or by its owner.</summary>
    internal bool IsDisposed => _disposed;

    /// <summary>What Settings calls when close to tray changes.</summary>
    public void SetCloseToTray(bool closeToTray) => CloseToTray = closeToTray;

    /// <summary>
    /// Makes the menu again, in the interface language now in force; what Settings calls after a language change.
    /// </summary>
    /// <remarks>wxKit 0.1.1 frees a menu only when a menu bar owns it, so the old one stays allocated.</remarks>
    public void RebuildMenu() {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _items.Clear();
        var menu = new Menu();
        // TRANSLATORS: The tray icon's menu. Its mnemonics (the letters after &) must differ from each other.
        Add(menu, _("&Show Ondine"), ShowWindow);
        Add(menu, _("&Pause all"), async () => await PauseAllAsync().ConfigureAwait(true));
        Add(menu, _("&Resume all"), async () => await ResumeAllAsync().ConfigureAwait(true));
        menu.AppendSeparator();
        Add(menu, _("E&xit"), Exit);
        _icon.Menu = menu;
    }

    /// <summary>The menu's Show and a double-click: the main window in front, with the focus in the list.</summary>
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

    /// <summary>Takes the icon out of the tray, so the application can end. On the GUI thread.</summary>
    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _host.Exiting -= OnExiting;
        _killSwitch.StateChanged -= OnKillSwitchChanged;
        _timer.Dispose();
        _icon.Dispose();
        _picture.Dispose();
    }

    /// <summary>Brings the tooltip up to date, changing the icon only when the text changed.</summary>
    internal void UpdateTooltip() {
        if (_disposed) {
            return;
        }

        var tooltip = TrayTooltip.Text(_killSwitch.State, _torrents.GetSnapshot());
        if (tooltip == Tooltip && _icon.IsIconInstalled) {
            return;
        }

        Tooltip = tooltip;
        if (TaskBarIcon.IsAvailable) {
            _icon.SetIcon(_picture, tooltip);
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

    private void Add(Menu menu, string label, Action action) {
        var item = menu.Append(StandardId.Any, label);
        item.Click += (_, _) => action();
        _items.Add(item);
    }
}
