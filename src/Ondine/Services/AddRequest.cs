namespace Oire.Ondine.Services;

/// <summary>One torrent to add: a magnet link or a <c>.torrent</c> file, as <see cref="InputParser"/> found it.</summary>
/// <param name="Kind">Whether <paramref name="Value"/> is a magnet link or a file.</param>
/// <param name="Value">The magnet link, or the full path of the <c>.torrent</c> file.</param>
internal sealed record AddRequest(AddRequestKind Kind, string Value) {
    /// <summary>A request for a magnet link.</summary>
    public static AddRequest Magnet(string link) => new(AddRequestKind.Magnet, link);

    /// <summary>A request for a <c>.torrent</c> file.</summary>
    public static AddRequest TorrentFile(string path) => new(AddRequestKind.TorrentFile, path);
}
