namespace Oire.Ondine.Engine;

/// <summary>
/// What keeps a torrent from running. A torrent with any hold is stopped and never counts against the
/// active-torrent limits; one with none runs or waits as Queued, as <see cref="RunPlanner"/> decides.
/// </summary>
/// <remarks>
/// <c>torrents.json</c> keeps each hold as a flag of its own: <c>userPaused</c>, <c>pausedByBlock</c>,
/// <c>pausedByMetered</c>, and <c>noSpaceError</c>, the text of a lack-of-space stop.
/// </remarks>
[Flags]
internal enum TorrentHolds {
    None = 0,

    /// <summary>The user paused it, or its seeding goal stopped it.</summary>
    User = 1,

    /// <summary>The kill switch stopped it, or holds it until the engine may start: the block set.</summary>
    Vpn = 2,

    /// <summary>It's paused while Windows reports the connection as metered.</summary>
    Metered = 4,

    /// <summary>It doesn't fit on its drive; the torrent's error text says by how much.</summary>
    NoSpace = 8,
}
