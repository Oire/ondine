namespace Oire.Ondine.Engine;

/// <summary>The contents of <c>torrents.json</c>: a format version and the torrents in the order they were added.</summary>
internal sealed record StoredTorrentList {
    /// <summary>The format version this build writes.</summary>
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;

    public IReadOnlyList<StoredTorrent> Torrents { get; init; } = [];
}
