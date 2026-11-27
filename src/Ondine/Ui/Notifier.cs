using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// Tells the user about background events: a download finished, the VPN lost and back, a torrent's error, and
/// torrents paused for a metered network and resumed. Each, when it's on in Settings, shows a Windows
/// notification, plays Ondine's sound for it, and is announced in the main window when the window is in front:
/// at high priority for VPN lost, medium otherwise. The user's own actions are announced by the window itself.
/// </summary>
/// <remarks>
/// The engine, the kill switch and the metered-network watch raise their events on thread-pool threads, so every
/// handler goes through <see cref="Application.Post"/>. The kill switch's changes reach the status bar through
/// the main window's own handler.
/// </remarks>
internal sealed class Notifier: IDisposable {
    private readonly ITorrentService _torrents;
    private readonly IKillSwitchState _killSwitch;
    private readonly IMeteredState _metered;
    private readonly Func<NotificationSettings> _settings;
    private readonly INotificationSink _sink;
    private readonly ISoundPlayer _sounds;
    private readonly Func<IAnnouncer?> _announcer;
    private KillSwitchState _lastState;
    private bool _vpnLost;
    private bool _pausedForMetered;
    private bool _disposed;

    /// <param name="torrents">The torrents, whose finished downloads and errors are told.</param>
    /// <param name="killSwitch">The kill switch, whose losses and recoveries of the VPN are told.</param>
    /// <param name="metered">Whether the network is metered, for the pauses it brings.</param>
    /// <param name="settings">The Notifications settings as they are now.</param>
    /// <param name="sink">Where notifications are shown.</param>
    /// <param name="sounds">What plays the sounds.</param>
    /// <param name="announcer">The main window's announcer while the window is in front, else null.</param>
    public Notifier(ITorrentService torrents, IKillSwitchState killSwitch, IMeteredState metered,
        Func<NotificationSettings> settings, INotificationSink sink, ISoundPlayer sounds, Func<IAnnouncer?> announcer) {
        _torrents = torrents ?? throw new ArgumentNullException(nameof(torrents));
        _killSwitch = killSwitch ?? throw new ArgumentNullException(nameof(killSwitch));
        _metered = metered ?? throw new ArgumentNullException(nameof(metered));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _sounds = sounds ?? throw new ArgumentNullException(nameof(sounds));
        _announcer = announcer ?? throw new ArgumentNullException(nameof(announcer));
        _lastState = killSwitch.State;

        _torrents.TorrentFinished += OnFinished;
        _torrents.TorrentFailed += OnFailed;
        _killSwitch.StateChanged += OnKillSwitchChanged;
        _metered.Changed += OnMeteredChanged;
    }

    /// <summary>Removes the handlers; nothing is told after it.</summary>
    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _torrents.TorrentFinished -= OnFinished;
        _torrents.TorrentFailed -= OnFailed;
        _killSwitch.StateChanged -= OnKillSwitchChanged;
        _metered.Changed -= OnMeteredChanged;
    }

    /// <summary>"Ubuntu 24.04 finished downloading."</summary>
    internal static string FinishedMessage(TorrentInfo torrent) => _("{0} finished downloading.", NameOf(torrent));

    /// <summary>"Ubuntu 24.04 stopped with an error: Not enough disk space."</summary>
    internal static string ErrorMessage(TorrentInfo torrent) => _(
        "{0} stopped with an error: {1}.",
        NameOf(torrent),
        String.IsNullOrWhiteSpace(torrent.ErrorText) ? _("Unknown error") : torrent.ErrorText.TrimEnd('.')
    );

    /// <summary>"WireGuard is not connected. Torrents are stopped until the VPN is back."</summary>
    internal static string VpnLostMessage(string? reason) => String.IsNullOrWhiteSpace(reason)
        ? _("Torrents are stopped until the VPN is back.")
        : _("{0}. Torrents are stopped until the VPN is back.", reason.TrimEnd('.'));

    // Raised on a thread-pool thread.
    private void OnFinished(object? sender, TorrentInfo torrent) => Post(() => Notify(
        SoundEvent.Finished,
        _("Download finished"),
        FinishedMessage(torrent),
        MessageIcon.Information,
        FinishedMessage(torrent)
    ));

    // Raised on a thread-pool thread.
    private void OnFailed(object? sender, TorrentInfo torrent) => Post(() => Notify(
        SoundEvent.Error,
        _("Torrent error"),
        ErrorMessage(torrent),
        MessageIcon.Error,
        ErrorMessage(torrent)
    ));

    // Raised on a thread-pool thread; the state is read now, so quick changes are told in order.
    private void OnKillSwitchChanged(object? sender, EventArgs e) {
        var state = _killSwitch.State;
        var reason = _killSwitch.Reason;
        Post(() => OnKillSwitchState(state, reason));
    }

    // Raised on a thread-pool thread, once the torrents are held or released.
    private void OnMeteredChanged(object? sender, EventArgs e) {
        var isMetered = _metered.IsMetered;
        Post(() => OnMetered(isMetered));
    }

    /// <summary>
    /// The VPN is lost when protection gives way to a block, and back when protection returns after a loss. The
    /// block the kill switch starts in, before it first finds the adapter, is neither.
    /// </summary>
    private void OnKillSwitchState(KillSwitchState state, string? reason) {
        var before = _lastState;
        _lastState = state;

        if (state == KillSwitchState.Blocked && before == KillSwitchState.Protected) {
            _vpnLost = true;
            Notify(
                SoundEvent.VpnLost,
                _("VPN lost"),
                VpnLostMessage(reason),
                MessageIcon.Warning,
                _("VPN lost. Torrents stopped."),
                AnnouncementPriority.High
            );
        } else if (state == KillSwitchState.Protected && _vpnLost) {
            _vpnLost = false;
            var message = _("Ondine is protected by the VPN again.");
            Notify(SoundEvent.VpnBack, _("VPN back"), message, MessageIcon.Information, message);
        } else if (state == KillSwitchState.Off) {
            _vpnLost = false;
        }
    }

    /// <summary>
    /// Torrents paused for a metered network, told when the network turns metered and some did pause; and their
    /// resume, when it isn't metered any more.
    /// </summary>
    private void OnMetered(bool isMetered) {
        if (isMetered) {
            if (_torrents.GetSnapshot().Any(static torrent => torrent.Status == TorrentStatus.PausedMetered)) {
                _pausedForMetered = true;
                Notify(
                    SoundEvent.Metered,
                    _("Paused: metered network"),
                    _("Torrents resume when the network isn't metered any more."),
                    MessageIcon.Information,
                    _("Paused: metered network.")
                );
            }
        } else if (_pausedForMetered) {
            _pausedForMetered = false;
            var message = _("The network isn't metered any more, so torrents resumed.");
            Notify(SoundEvent.Metered, _("Resumed"), message, MessageIcon.Information, message);
        }
    }

    /// <summary>Plays the sound, shows the notification and announces the event, as far as Settings let it.</summary>
    private void Notify(SoundEvent kind, string title, string message, MessageIcon icon, string announcement,
        AnnouncementPriority priority = AnnouncementPriority.Medium) {
        var decision = NotificationFilter.Decide(_settings(), kind);
        if (!decision.IsEnabled) {
            return;
        }

        if (decision.PlaySound) {
            _sounds.Play(kind);
        }

        if (decision.ShowNotification) {
            _sink.Show(title, message, icon);
        }

        _announcer()?.Announce(announcement, priority);
    }

    /// <summary>Runs <paramref name="action"/> on the GUI thread, unless the notifier is gone by then.</summary>
    private void Post(Action action) {
        try {
            Application.Post(() => {
                if (!_disposed) {
                    action();
                }
            });
        } catch (InvalidOperationException) {
            // No application is running any more.
        }
    }

    private static string NameOf(TorrentInfo torrent) => torrent.Name.Length > 0 ? torrent.Name : _("A torrent");
}
