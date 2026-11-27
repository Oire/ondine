namespace Oire.Ondine.Engine;

/// <summary>Where a stored torrent comes from.</summary>
internal enum TorrentSourceKind {
    /// <summary>A magnet link; its details come from the cache or from peers.</summary>
    Magnet,

    /// <summary>A copy of the <c>.torrent</c> file, kept in the data folder.</summary>
    File,
}
