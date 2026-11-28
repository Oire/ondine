using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Utils;
using Serilog;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>
/// Puts the settings the Settings dialog collected in force, on OK or Apply: saves them through
/// <see cref="SettingsService"/>, then hands each change to the part that owns it. Nothing changes while the user
/// moves through the fields: turning the kill switch on or choosing another adapter stops and rebinds the engine.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>General: <see cref="IAutostart"/>, close to tray (<see cref="TrayIcon.SetCloseToTray"/>), the show/hide
/// key (<see cref="HotkeyHandler"/>), and reserving disk space (through
/// <see cref="ITorrentService.ApplyOptionsAsync"/>). The default folder and asking before adding are read from
/// the settings each time a torrent is added.</item>
/// <item>Connection: <see cref="ITorrentService.ApplyOptionsAsync"/> (port, connections, speed limits),
/// <see cref="ITorrentService.SetSeedingGoal"/>, <see cref="ITorrentService.SetRunLimitsAsync"/>, and pausing on
/// metered networks (<see cref="IMeteredWatch"/>).</item>
/// <item>VPN protection: <see cref="IKillSwitchControl.ConfigureAsync"/>.</item>
/// <item>Notifications: nothing to hand over. <see cref="Notifier"/> reads them, through
/// <see cref="NotificationFilter"/>, for each event, the sounds included.</item>
/// <item>The interface language: once the dialog has closed, <see cref="ApplyLanguage"/>.</item>
/// </list>
/// Only what changed is handed over, so applying the same settings twice changes nothing.
/// </remarks>
internal sealed class SettingsApplier {
    private static readonly ILogger Logger = Log.ForContext<SettingsApplier>();

    private readonly SettingsService _settings;
    private readonly ITorrentService _torrents;
    private readonly IKillSwitchControl _killSwitch;
    private readonly IMeteredWatch _metered;
    private readonly IAutostart _autostart;
    private readonly MainWindowHost? _host;

    /// <param name="settings">Where the settings are saved.</param>
    /// <param name="torrents">The engine's options, the seeding goal and the active-torrent limits.</param>
    /// <param name="killSwitch">The kill switch.</param>
    /// <param name="metered">The metered-network watch.</param>
    /// <param name="autostart">Starting with Windows.</param>
    /// <param name="host">The main window's host, rebuilt for a language change; null when there's none.</param>
    public SettingsApplier(SettingsService settings, ITorrentService torrents, IKillSwitchControl killSwitch,
        IMeteredWatch metered, IAutostart autostart, MainWindowHost? host) {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        _metered = metered ?? throw new ArgumentNullException(nameof(metered));
        _autostart = autostart ?? throw new ArgumentNullException(nameof(autostart));
        _host = host;
    }

    /// <summary>The tray icon, once there is one; it owns close to tray.</summary>
    public TrayIcon? Tray { get; set; }

    /// <summary>The global show/hide key, once there is one.</summary>
    public HotkeyHandler? Hotkeys { get; set; }

    /// <summary>
    /// Saves the four pages of <paramref name="edited"/> (the view stays as it is now), then hands each change to
    /// the part that owns it. Call it on the GUI thread: the tray icon and the hotkey live there.
    /// </summary>
    /// <returns>Whether they were saved, whether the language changed, and what couldn't be applied.</returns>
    public async Task<SettingsApplyResult> ApplyAsync(AppSettings edited) {
        ArgumentNullException.ThrowIfNull(edited);
        var previous = _settings.Current;
        var next = previous with {
            General = edited.General,
            Connection = edited.Connection,
            // The first-run prompt keeps its own record.
            Vpn = edited.Vpn with {
                FirstRunPromptShown = previous.Vpn.FirstRunPromptShown || edited.Vpn.FirstRunPromptShown,
            },
            Notifications = edited.Notifications,
        };

        var saved = _settings.Update(next);
        if (!saved) {
            Logger.Warning("Settings: the changes are in force, but they weren't saved to {Path}", _settings.FilePath);
        }

        next = _settings.Current;
        List<string> problems = [];
        if (!saved) {
            problems.Add(_("The settings couldn't be saved, so they last only until Ondine closes."));
        }

        ApplyGeneral(previous.General, next.General, problems);
        await ApplyConnectionAsync(previous, next, problems).ConfigureAwait(true);
        await ApplyVpnAsync(previous.Vpn, next.Vpn, problems).ConfigureAwait(true);

        var languageChanged = !String.Equals(previous.General.Language, next.General.Language,
            StringComparison.OrdinalIgnoreCase);
        return new SettingsApplyResult(saved, languageChanged, problems);
    }

    /// <summary>
    /// Puts the interface in the language <paramref name="setting"/> names, then rebuilds the main window in it,
    /// which is what flips the layout for Hebrew, and the tray icon's menu; the new window says "Language changed",
    /// in the new language. Call it once the Settings dialog has closed, on the GUI thread.
    /// </summary>
    /// <returns>The new main window, or null when there's none.</returns>
    public MainWindow? ApplyLanguage(string setting) {
        var applied = InterfaceLanguage.Apply(setting);
        Logger.Information("Settings: the interface language is now {Language}", applied);

        var old = _host?.Current;
        if (_host is null || old is null) {
            Tray?.RebuildMenu();
            return null;
        }

        var inFront = old.IsShown && !old.IsIconized;
        var window = _host.Rebuild();
        if (Tray is { IsDisposed: false } tray) {
            tray.RebuildMenu();
        }

        if (inFront) {
            window.Raise();
            window.TorrentList.SetFocus();
        }

        window.Announcer.Announce(_("Language changed"), AnnouncementPriority.Medium);
        return window;
    }

    private void ApplyGeneral(GeneralSettings previous, GeneralSettings next, List<string> problems) {
        if (previous.StartWithWindows != next.StartWithWindows && !_autostart.Apply(next.StartWithWindows)) {
            problems.Add(next.StartWithWindows
                ? _("Windows didn't let Ondine start when you sign in.")
                : _("Windows didn't let Ondine stop starting when you sign in."));
        }

        if (Tray is { IsDisposed: false } tray) {
            tray.SetCloseToTray(next.CloseToTray);
        }

        if (Hotkeys is { } hotkeys && !String.Equals(previous.ShowHideHotkey, next.ShowHideHotkey,
            StringComparison.OrdinalIgnoreCase)) {
            if (!hotkeys.Apply(next.ShowHideHotkey, announce: false) && Hotkey.TryParse(next.ShowHideHotkey,
                out var hotkey) && hotkey is not null) {
                problems.Add(HotkeyHandler.TakenMessage(hotkey));
            }
        }
    }

    private async Task ApplyConnectionAsync(AppSettings previous, AppSettings next, List<string> problems) {
        var options = SettingsMapper.ToEngineOptions(next);
        if (options != SettingsMapper.ToEngineOptions(previous)) {
            try {
                await _torrents.ApplyOptionsAsync(options).ConfigureAwait(true);
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                Logger.Error(ex, "Settings: the connection settings couldn't be applied to the engine");
                problems.Add(_("The connection settings couldn't be applied: {0}", ex.Message));
            }
        }

        var goal = SettingsMapper.ToSeedingGoal(next.Connection);
        if (goal != SettingsMapper.ToSeedingGoal(previous.Connection)) {
            _torrents.SetSeedingGoal(goal);
        }

        var limits = SettingsMapper.ToRunLimits(next.Connection);
        if (limits != SettingsMapper.ToRunLimits(previous.Connection)) {
            try {
                await _torrents.SetRunLimitsAsync(limits).ConfigureAwait(true);
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                Logger.Error(ex, "Settings: the active-torrent limits couldn't be applied");
                problems.Add(_("The limits on active torrents couldn't be applied: {0}", ex.Message));
            }
        }

        var pause = SettingsMapper.ToPauseOnMetered(next.Connection);
        if (pause != SettingsMapper.ToPauseOnMetered(previous.Connection)) {
            try {
                await _metered.ConfigureAsync(pause).ConfigureAwait(true);
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                Logger.Error(ex, "Settings: pausing on metered networks couldn't be changed");
                problems.Add(_("Pausing on metered networks couldn't be changed: {0}", ex.Message));
            }
        }
    }

    private async Task ApplyVpnAsync(VpnSettings previous, VpnSettings next, List<string> problems) {
        var options = SettingsMapper.ToKillSwitchOptions(next);
        if (options == SettingsMapper.ToKillSwitchOptions(previous)) {
            return;
        }

        try {
            await _killSwitch.ConfigureAsync(options).ConfigureAwait(true);
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            Logger.Error(ex, "Settings: the kill switch settings couldn't be applied");
            problems.Add(_("VPN protection couldn't be changed: {0}", ex.Message));
        }
    }
}
