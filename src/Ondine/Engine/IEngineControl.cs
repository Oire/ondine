using System.Net;

namespace Oire.Ondine.Engine;

/// <summary>
/// What the kill switch asks of the engine: the first start, stopping for a block, rebinding to new addresses,
/// and resuming what a block stopped. <see cref="TorrentService"/> implements it; the kill switch's tests use a
/// recording fake.
/// </summary>
/// <remarks>
/// The torrents a block stopped are the block set: each is persisted as <c>pausedByBlock</c> and shows Blocked by
/// VPN until it's resumed.
/// </remarks>
internal interface IEngineControl {
    /// <summary>
    /// The first start. Every torrent the user didn't pause starts, those an earlier block stopped included, and
    /// the block set is cleared. A torrent that doesn't fit on its drive stays stopped with the lack-of-space
    /// error. Until this runs, nothing starts: added torrents go into the block set unstarted.
    /// </summary>
    Task StartAsync();

    /// <summary>
    /// Blocks every new socket at once, then takes the listener and DHT away, then stops every running torrent
    /// and puts it into the block set. A torrent that fails to stop is logged, and the others are still stopped.
    /// </summary>
    Task StopForBlockAsync();

    /// <summary>
    /// Binds every socket to <paramref name="ipv4"/> and <paramref name="ipv6"/>, or to any address when both are
    /// null (the kill switch is off), and moves the listener and DHT there.
    /// </summary>
    /// <param name="ipv4">The VPN adapter's IPv4 address, or null with <paramref name="ipv6"/> null.</param>
    /// <param name="ipv6">The adapter's IPv6 address, or null when it has none.</param>
    /// <exception cref="ArgumentException">
    /// An address can't be bound, or only an IPv6 address was given. Every socket stays blocked then.
    /// </exception>
    Task RebindAsync(IPAddress? ipv4, IPAddress? ipv6);

    /// <summary>
    /// Starts the torrents in the block set, then clears it. Nothing starts while the kill switch is blocking.
    /// </summary>
    Task ResumeAfterBlockAsync();
}
