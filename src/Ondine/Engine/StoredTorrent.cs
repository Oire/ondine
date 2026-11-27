namespace Oire.Ondine.Engine;

/// <summary>
/// One torrent as <c>torrents.json</c> keeps it between sessions: where it comes from, where it's saved, its
/// holds and its cumulative totals. Missing properties take these defaults, so later versions can add some.
/// </summary>
internal sealed record StoredTorrent {
    /// <summary>The info hash in lower-case hexadecimal.</summary>
    public string Id { get; init; } = "";

    public TorrentSource? Source { get; init; }

    /// <summary>The folder the torrent is saved in.</summary>
    public string SaveFolder { get; init; } = "";

    /// <summary>The indexes of the files that aren't downloaded.</summary>
    public IReadOnlyList<int> SkippedFiles { get; init; } = [];

    /// <summary>Whether the user paused it, or its seeding goal stopped it.</summary>
    public bool UserPaused { get; init; }

    /// <summary>Whether the kill switch stopped it.</summary>
    public bool PausedByBlock { get; init; }

    /// <summary>Whether it was paused for a metered network.</summary>
    public bool PausedByMetered { get; init; }

    /// <summary>The text of a lack-of-space stop, or null.</summary>
    public string? NoSpaceError { get; init; }

    /// <summary>
    /// Whether the user resumed it after it reached its seeding goal, so the goal doesn't stop it again.
    /// </summary>
    public bool ResumedPastGoal { get; init; }

    /// <summary>When it was added, in UTC.</summary>
    public DateTime Added { get; init; }

    /// <summary>The bytes uploaded over every session.</summary>
    public long UploadedBytes { get; init; }

    /// <summary>The bytes downloaded over every session.</summary>
    public long DownloadedBytes { get; init; }

    /// <summary>The seconds spent seeding over every session.</summary>
    public long SeedingSeconds { get; init; }
}
