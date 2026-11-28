namespace Oire.Ondine.Engine;

/// <summary>The contents of <c>torrents.json</c>: a format version and the torrents in the order they were added.</summary>
/// <remarks>
/// Setters rather than <c>init</c>, so missing properties keep their defaults; see <see cref="StoredTorrent"/>.
/// </remarks>
internal sealed record StoredTorrentList {
    /// <summary>The format version this build writes.</summary>
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public IReadOnlyList<StoredTorrent> Torrents { get; set; } = [];
}
