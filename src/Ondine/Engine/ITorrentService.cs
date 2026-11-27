namespace Oire.Ondine.Engine;

/// <summary>
/// Everything the interface asks of the engine, in Ondine's own records. <c>Ui/</c> tests use a fake of it.
/// </summary>
/// <remarks>
/// The events are raised on the thread the change happens on, usually a thread-pool thread, so every
/// interface handler goes through <c>Application.Post</c>.
/// </remarks>
internal interface ITorrentService {
    /// <summary>A torrent was added.</summary>
    event EventHandler<TorrentInfo>? TorrentAdded;

    /// <summary>A download finished: the torrent went from Downloading to Seeding.</summary>
    event EventHandler<TorrentInfo>? TorrentFinished;

    /// <summary>A torrent stopped with an error, a lack of disk space included.</summary>
    event EventHandler<TorrentInfo>? TorrentFailed;

    /// <summary>Every torrent, in the order they were added.</summary>
    IReadOnlyList<TorrentInfo> GetSnapshot();

    /// <summary>What a torrent file holds, without adding it. A file that can't be read gives a reason.</summary>
    Task<TorrentFileInfo> ReadTorrentFileAsync(string path);

    /// <summary>Adds a magnet link, saving into <paramref name="folder"/>, and starts it.</summary>
    Task<AddResult> AddMagnetAsync(string uri, string folder);

    /// <summary>
    /// Adds a torrent file, saving into <paramref name="folder"/>, and starts it. The files whose indexes
    /// are in <paramref name="skippedFiles"/> aren't downloaded.
    /// </summary>
    Task<AddResult> AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null);

    /// <summary>Pauses a torrent; it stays paused until the user resumes it.</summary>
    Task PauseAsync(string id);

    /// <summary>
    /// Resumes a torrent. One that still doesn't fit on its drive stays stopped with the lack-of-space error,
    /// and <see cref="TorrentFailed"/> is raised again.
    /// </summary>
    Task ResumeAsync(string id);

    /// <summary>Removes a torrent, and with <paramref name="deleteFiles"/> its downloaded files too.</summary>
    Task RemoveAsync(string id, bool deleteFiles);

    Task PauseAllAsync();

    Task ResumeAllAsync();

    /// <summary>Applies changed settings to the running engine; the only way settings reach it.</summary>
    Task ApplyOptionsAsync(EngineOptions options);

    /// <summary>
    /// Sets when finished torrents stop seeding. A torrent that reaches the goal is paused, and seeds on once
    /// the user resumes it.
    /// </summary>
    void SetSeedingGoal(SeedingGoal goal);
}
