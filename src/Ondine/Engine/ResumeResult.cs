namespace Oire.Ondine.Engine;

/// <summary>What came of a resume the user asked for.</summary>
internal enum ResumeResult {
    /// <summary>The torrent runs again, or was already running.</summary>
    Resumed,

    /// <summary>
    /// Nothing changed: the kill switch is blocking, so nothing may start. The interface announces
    /// "Resume blocked, your VPN is off".
    /// </summary>
    BlockedByVpn,

    /// <summary>
    /// The torrent still doesn't fit on its drive and stays stopped with the lack-of-space error;
    /// <see cref="ITorrentService.TorrentFailed"/> is raised for it.
    /// </summary>
    NotEnoughSpace,

    /// <summary>There's no torrent with that Id.</summary>
    NotFound,
}
