namespace Oire.Ondine.Services;

/// <summary>What an <see cref="AddRequest"/> names.</summary>
internal enum AddRequestKind {
    /// <summary>A magnet link.</summary>
    Magnet,

    /// <summary>The full path of a <c>.torrent</c> file.</summary>
    TorrentFile,
}
