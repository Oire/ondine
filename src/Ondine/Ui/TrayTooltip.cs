using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using static WxKit.Gettext;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>
/// The tray icon's tooltip, plain logic: "Ondine: Protected by the VPN, 2 downloading" while the kill switch is
/// on, and "Ondine: 2 downloading" while it's off.
/// </summary>
internal static class TrayTooltip {
    /// <summary>The longest tooltip Windows shows; the rest would be cut off.</summary>
    public const int MaxLength = 127;

    /// <summary>The tooltip for the kill switch's <paramref name="state"/> and <paramref name="torrents"/>.</summary>
    public static string Text(KillSwitchState state, IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);

        var downloading = torrents.Count(static torrent => torrent.Status == TorrentStatus.Downloading);
        // TRANSLATORS: In the tray icon's tooltip: how many torrents are downloading now.
        var count = _n("{0} downloading", "{0} downloading", downloading, Formatting.Count(downloading));
        var vpn = state switch {
            KillSwitchState.Protected => _("Protected by the VPN"),
            KillSwitchState.Blocked => _("Blocked, the VPN is off"),
            _ => null,
        };

        var text = vpn is null
            // TRANSLATORS: The tray icon's tooltip: the app's name, then what it's doing.
            ? _("{0}: {1}", App.Name, count)
            // TRANSLATORS: The tray icon's tooltip: the app's name, the VPN's state, then what it's doing.
            : _("{0}: {1}, {2}", App.Name, vpn, count);

        return text.Length <= MaxLength ? text : text[..MaxLength];
    }
}
