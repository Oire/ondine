namespace Oire.Ondine.Engine;

/// <summary>
/// Where a stored torrent comes from: a magnet link, or the copy of its <c>.torrent</c> file in the data folder
/// (<c>torrents\&lt;id&gt;.torrent</c>, relative to the data folder).
/// </summary>
internal sealed record TorrentSource {
    public TorrentSourceKind Kind { get; init; }

    /// <summary>The magnet link, or the path of the <c>.torrent</c> copy relative to the data folder.</summary>
    public string Value { get; init; } = "";

    public static TorrentSource FromMagnet(string uri) => new() { Kind = TorrentSourceKind.Magnet, Value = uri };

    public static TorrentSource FromFile(string relativePath) =>
        new() { Kind = TorrentSourceKind.File, Value = relativePath };
}
