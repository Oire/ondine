namespace Oire.Ondine.Engine;

/// <summary>
/// One torrent as the interface sees it, at the moment the snapshot was taken. Nothing outside
/// <c>Engine/</c> sees MonoTorrent's own types.
/// </summary>
internal sealed record TorrentInfo {
    /// <summary>The info hash in lower-case hexadecimal, which identifies the torrent.</summary>
    public required string Id { get; init; }

    /// <summary>The torrent's name, or an empty string while a magnet link has no name yet.</summary>
    public required string Name { get; init; }

    public required TorrentStatus Status { get; init; }

    /// <summary>How much of the wanted files is downloaded, from 0 to 1.</summary>
    public double Progress { get; init; }

    /// <summary>Whether every wanted file is downloaded.</summary>
    public bool IsComplete { get; init; }

    /// <summary>The size of the wanted files in bytes; 0 while a magnet link's details are unknown.</summary>
    public long Size { get; init; }

    /// <summary>The download rate in bytes per second.</summary>
    public long DownloadRate { get; init; }

    /// <summary>The upload rate in bytes per second.</summary>
    public long UploadRate { get; init; }

    /// <summary>Connected peers that have the whole torrent.</summary>
    public int SeedsConnected { get; init; }

    /// <summary>Seeds in the whole swarm, from the trackers' scrapes, or null when no tracker said.</summary>
    public int? SeedsTotal { get; init; }

    /// <summary>Connected peers that don't have the whole torrent.</summary>
    public int PeersConnected { get; init; }

    /// <summary>Peers in the whole swarm, from the trackers' scrapes, or null when no tracker said.</summary>
    public int? PeersTotal { get; init; }

    /// <summary>The time left at the current rate, zero when complete, or null when it can't be told.</summary>
    public TimeSpan? TimeLeft { get; init; }

    /// <summary>Bytes uploaded divided by bytes downloaded.</summary>
    public double Ratio { get; init; }

    /// <summary>The folder the torrent is saved in.</summary>
    public required string SavePath { get; init; }

    /// <summary>
    /// Why the torrent stopped, in plain words, when <see cref="Status"/> is <see cref="TorrentStatus.Error"/>.
    /// </summary>
    public string? ErrorText { get; init; }
}
