namespace Oire.Ondine.Engine;

/// <summary>
/// What the Details dialog shows about one torrent, at the moment it was read: the general facts, the trackers
/// and the files. The peers come separately, from <see cref="ITorrentService.GetPeersAsync"/>, since they change
/// all the time and the dialog reloads them only when asked.
/// </summary>
internal sealed record TorrentDetails {
    /// <summary>The info hash in lower-case hexadecimal, which identifies the torrent.</summary>
    public required string Id { get; init; }

    /// <summary>The torrent's name, or an empty string while a magnet link has no name yet.</summary>
    public required string Name { get; init; }

    /// <summary>The folder the torrent is saved in.</summary>
    public required string SavePath { get; init; }

    /// <summary>The size of the wanted files in bytes; 0 while a magnet link's details are unknown.</summary>
    public long Size { get; init; }

    /// <summary>When the torrent was first added.</summary>
    public DateTimeOffset Added { get; init; }

    /// <summary>The info hash as the torrent's own page or a tracker shows it, in lower-case hexadecimal.</summary>
    public required string InfoHash { get; init; }

    /// <summary>The comment in the torrent file, or an empty string when there's none.</summary>
    public string Comment { get; init; } = "";

    /// <summary>Whether the file list is known: false while a magnet link's details are being fetched.</summary>
    public bool HasMetadata { get; init; }

    /// <summary>Every tracker, tier by tier, in the torrent's own order.</summary>
    public IReadOnlyList<TrackerDetails> Trackers { get; init; } = [];

    /// <summary>Every file, sorted by its path inside the torrent, so each folder's files sit together.</summary>
    public IReadOnlyList<FileDetails> Files { get; init; } = [];
}
