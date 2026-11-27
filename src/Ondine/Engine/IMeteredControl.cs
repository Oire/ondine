namespace Oire.Ondine.Engine;

/// <summary>
/// What pausing on metered networks asks of the engine: hold the torrents while the connection is metered, and
/// let them go when it isn't. <see cref="TorrentService"/> implements it; <c>MeteredNetworkService</c> calls it,
/// and its tests use a recording fake.
/// </summary>
/// <remarks>
/// The <see cref="TorrentHolds.Metered"/> hold is independent of the kill switch's
/// <see cref="TorrentHolds.Vpn"/> hold: a torrent runs only when it has neither.
/// </remarks>
internal interface IMeteredControl {
    /// <summary>
    /// Gives every torrent that runs or waits as Queued the <see cref="TorrentHolds.Metered"/> hold, persisted as
    /// <c>pausedByMetered</c>, and stops those that run, so they show Paused (metered network). Torrents added
    /// from now on get it too, until <see cref="ReleaseMeteredAsync"/>. The user can still resume one by hand.
    /// </summary>
    Task HoldForMeteredAsync();

    /// <summary>
    /// Clears the <see cref="TorrentHolds.Metered"/> hold of every torrent, and starts those nothing else holds.
    /// </summary>
    Task ReleaseMeteredAsync();
}
