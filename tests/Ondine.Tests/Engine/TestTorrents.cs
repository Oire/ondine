using MonoTorrent;
using MonoTorrent.BEncoding;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// Small torrents made on the fly in a temporary folder: data files with random bytes, the torrent file,
/// and its magnet link. Nothing announces anywhere unless a tracker is given; by default the torrents have no
/// trackers.
/// </summary>
internal static class TestTorrents {
    /// <summary>The piece length of every test torrent.</summary>
    public const int PieceLength = 16 * 1024;

    /// <summary>
    /// Creates <paramref name="name"/> under <paramref name="root"/> with one file per entry of
    /// <paramref name="files"/>, and its torrent file next to it.
    /// </summary>
    /// <param name="root">The folder the torrent's own folder and the torrent file are made in.</param>
    /// <param name="name">The torrent's name, which is also the name of its folder.</param>
    /// <param name="files">Each file's path inside the torrent's folder and its size.</param>
    public static Task<TestTorrent> CreateAsync(string root, string name, params (string Path, int Size)[] files) =>
        CreateWithTrackerAsync(root, name, null, files);

    /// <summary>
    /// Creates a torrent as <see cref="CreateAsync"/> does, announcing to <paramref name="announce"/> when it's
    /// given.
    /// </summary>
    public static Task<TestTorrent> CreateWithTrackerAsync(
        string root,
        string name,
        Uri? announce,
        params (string Path, int Size)[] files
    ) => CreateWithAsync(root, name, announce, null, files);

    /// <summary>
    /// Creates a torrent as <see cref="CreateAsync"/> does, announcing to <paramref name="announce"/> and carrying
    /// <paramref name="comment"/> when they're given.
    /// </summary>
    public static async Task<TestTorrent> CreateWithAsync(
        string root,
        string name,
        Uri? announce,
        string? comment,
        params (string Path, int Size)[] files
    ) {
        var dataFolder = Path.Combine(root, name);
        Directory.CreateDirectory(dataFolder);

        foreach (var (path, size) in files) {
            var full = Path.Combine(dataFolder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllBytesAsync(full, RandomBytes(size));
        }

        var creator = new TorrentCreator(TorrentType.V1Only) { PieceLength = PieceLength };

        if (announce is not null) {
            creator.Announce = announce.ToString();
        }

        if (comment is not null) {
            creator.Comment = comment;
        }

        var source = new TorrentFileSource(dataFolder) { TorrentName = name };
        BEncodedDictionary encoded = await creator.CreateAsync(source);
        var torrentPath = Path.Combine(root, name + ".torrent");
        await File.WriteAllBytesAsync(torrentPath, encoded.Encode());
        var torrent = Torrent.Load(encoded);

        return new TestTorrent(
            torrentPath,
            dataFolder,
            TorrentService.IdOf(torrent.InfoHashes),
            $"magnet:?xt=urn:btih:{torrent.InfoHashes.V1!.ToHex()}&dn={Uri.EscapeDataString(name)}",
            encoded.Encode(),
            files.Length == 1 ? dataFolder : root
        );
    }

    private static byte[] RandomBytes(int size) {
        var bytes = new byte[size];
        Random.Shared.NextBytes(bytes);
        return bytes;
    }
}
