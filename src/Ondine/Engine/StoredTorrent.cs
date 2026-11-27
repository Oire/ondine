namespace Oire.Ondine.Engine;

/// <summary>
/// One torrent as <c>torrents.json</c> keeps it between sessions: where it comes from, where it's saved, its
/// holds and its cumulative totals. Missing properties take these defaults, so later versions can add some.
/// </summary>
/// <remarks>
/// The properties have setters rather than <c>init</c> on purpose: System.Text.Json's source generator sets
/// every <c>init</c> property when it creates a record, so a property missing from the file would get
/// <c>false</c>, 0 or null instead of the default written here. Treat a loaded instance as read-only all the
/// same, and make changes with <c>with</c>. The same goes for <see cref="StoredTorrentList"/> and
/// <see cref="TorrentSource"/>.
/// </remarks>
internal sealed record StoredTorrent {
    /// <summary>The info hash in lower-case hexadecimal.</summary>
    public string Id { get; set; } = "";

    public TorrentSource? Source { get; set; }

    /// <summary>The folder the torrent is saved in.</summary>
    public string SaveFolder { get; set; } = "";

    /// <summary>The indexes of the files that aren't downloaded.</summary>
    public IReadOnlyList<int> SkippedFiles { get; set; } = [];

    /// <summary>Whether the user paused it, or its seeding goal stopped it.</summary>
    public bool UserPaused { get; set; }

    /// <summary>Whether the kill switch stopped it.</summary>
    public bool PausedByBlock { get; set; }

    /// <summary>Whether it was paused for a metered network.</summary>
    public bool PausedByMetered { get; set; }

    /// <summary>The text of a lack-of-space stop, or null.</summary>
    public string? NoSpaceError { get; set; }

    /// <summary>
    /// Whether the user resumed it after it reached its seeding goal, so the goal doesn't stop it again.
    /// </summary>
    public bool ResumedPastGoal { get; set; }

    /// <summary>When it was added, in UTC.</summary>
    public DateTime Added { get; set; }

    /// <summary>The bytes uploaded over every session.</summary>
    public long UploadedBytes { get; set; }

    /// <summary>The bytes downloaded over every session.</summary>
    public long DownloadedBytes { get; set; }

    /// <summary>The seconds spent seeding over every session.</summary>
    public long SeedingSeconds { get; set; }
}
