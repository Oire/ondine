using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// The text of the main window's status bar, one string per field: how many torrents are shown, the total speeds,
/// and the network (the kill switch while it's on, and a metered network that pauses torrents).
/// </summary>
internal static class StatusBarText {
    /// <summary>How many fields the status bar has.</summary>
    public const int FieldCount = 3;

    /// <summary>Every field, in order.</summary>
    /// <param name="torrents">Every torrent, the ones the filter leaves out included.</param>
    /// <param name="shown">How many the list shows.</param>
    /// <param name="filter">The Show filter.</param>
    /// <param name="killSwitch">The kill switch's state.</param>
    /// <param name="blockReason">Why the kill switch blocks, in plain words; null when it says nothing.</param>
    /// <param name="isMetered">Whether Windows reports the connection as metered.</param>
    public static IReadOnlyList<string> Fields(
        IReadOnlyList<TorrentInfo> torrents,
        int shown,
        ListFilter filter,
        KillSwitchState killSwitch,
        string? blockReason,
        bool isMetered
    ) {
        ArgumentNullException.ThrowIfNull(torrents);
        return [
            Counts(shown, torrents.Count, filter),
            Speeds(torrents),
            Network(killSwitch, blockReason, isMetered, torrents),
        ];
    }

    /// <summary>"12 torrents", or with a filter "Showing 3 of 12".</summary>
    public static string Counts(int shown, int total, ListFilter filter) => filter == ListFilter.All
        ? _n("{0} torrent", "{0} torrents", total, Formatting.Count(total))
        : _("Showing {0} of {1}", Formatting.Count(shown), Formatting.Count(total));

    /// <summary>The total download and upload speeds: "Down 1.5 MB/s, up 300 KB/s".</summary>
    public static string Speeds(IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        var down = torrents.Sum(static torrent => torrent.DownloadRate);
        var up = torrents.Sum(static torrent => torrent.UploadRate);
        return _("Down {0}, up {1}", Formatting.Speed(down), Formatting.Speed(up));
    }

    /// <summary>
    /// The VPN's state while the kill switch is on, and a metered network while torrents are paused for it; empty
    /// when there's nothing to say. With the kill switch off, nothing is said about a VPN.
    /// </summary>
    public static string Network(KillSwitchState killSwitch, string? blockReason, bool isMetered,
        IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        var vpn = killSwitch switch {
            KillSwitchState.Protected => _("Protected by the VPN"),
            KillSwitchState.Blocked => String.IsNullOrWhiteSpace(blockReason)
                ? _("Blocked, the VPN is off")
                : _("Blocked: {0}", blockReason),
            _ => null,
        };
        var metered = isMetered && torrents.Any(static torrent => torrent.Status == TorrentStatus.PausedMetered)
            ? _("Paused on a metered network")
            : null;

        return (vpn, metered) switch {
            (null, null) => String.Empty,
            (string only, null) => only,
            (null, string only) => only,
            // TRANSLATORS: The VPN's state, then that torrents are paused on a metered network.
            _ => _("{0}, {1}", vpn, metered),
        };
    }
}
