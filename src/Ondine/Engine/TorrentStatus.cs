namespace Oire.Ondine.Engine;

/// <summary>
/// What a torrent is doing, in the words the list shows. The same words as Ondine Web, plus the
/// desktop's own <see cref="PausedMetered"/> and <see cref="BlockedByVpn"/>.
/// </summary>
internal enum TorrentStatus {
    /// <summary>A magnet link whose details (the file list) haven't arrived yet.</summary>
    FetchingDetails,

    /// <summary>The files on disk are being checked against the torrent.</summary>
    Checking,

    /// <summary>Waiting for a free slot under the active-torrent limits.</summary>
    Queued,

    Downloading,

    Seeding,

    Paused,

    /// <summary>Paused because Windows reports the connection as metered.</summary>
    PausedMetered,

    /// <summary>Stopped by the kill switch because the VPN isn't connected.</summary>
    BlockedByVpn,

    /// <summary>Stopped by a problem; <see cref="TorrentInfo.ErrorText"/> says which.</summary>
    Error,
}
