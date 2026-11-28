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

    /// <summary>
    /// The details of one torrent as they are now (its folder, trackers and files), or null when there's no torrent
    /// with that Id.
    /// </summary>
    Task<TorrentDetails?> GetDetailsAsync(string id);

    /// <summary>
    /// The peers one torrent is connected to now, sorted by address; empty when it has none, or when there's no
    /// torrent with that Id.
    /// </summary>
    Task<IReadOnlyList<PeerDetails>> GetPeersAsync(string id);

    /// <summary>What a torrent file holds, without adding it. A file that can't be read gives a reason.</summary>
    Task<TorrentFileInfo> ReadTorrentFileAsync(string path);

    /// <summary>
    /// Adds a magnet link, saving into <paramref name="folder"/>, and starts it; while the kill switch is
    /// blocking, it waits as Blocked by VPN.
    /// </summary>
    Task<AddResult> AddMagnetAsync(string uri, string folder);

    /// <summary>
    /// Adds a torrent file, saving into <paramref name="folder"/>, and starts it; while the kill switch is
    /// blocking, it waits as Blocked by VPN. The files whose indexes are in <paramref name="skippedFiles"/>
    /// aren't downloaded.
    /// </summary>
    Task<AddResult> AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null);

    /// <summary>
    /// Pauses a torrent; it stays paused until the user resumes it. A torrent the kill switch stopped becomes
    /// the user's pause.
    /// </summary>
    Task PauseAsync(string id);

    /// <summary>
    /// Resumes a torrent. While the kill switch is blocking, nothing changes and the result says so. One that
    /// still doesn't fit on its drive stays stopped with the lack-of-space error, and
    /// <see cref="TorrentFailed"/> is raised again. One the kill switch stopped leaves the block set, and one a
    /// metered network paused runs on that network. A queued torrent goes first in its group and starts; the
    /// last of the group to start waits as Queued instead.
    /// </summary>
    Task<ResumeResult> ResumeAsync(string id);

    /// <summary>
    /// Removes a torrent, and with <paramref name="deleteFiles"/> its downloaded files too. Once it has stopped, it's
    /// gone from the list even when some of its files can't be deleted.
    /// </summary>
    /// <returns>How many of its files are still there, because another program has them open; 0 normally.</returns>
    Task<int> RemoveAsync(string id, bool deleteFiles);

    Task PauseAllAsync();

    /// <summary>
    /// Resumes every torrent, as <see cref="ResumeAsync"/> does each: <see cref="ResumeResult.BlockedByVpn"/>
    /// while the kill switch is blocking, <see cref="ResumeResult.NotEnoughSpace"/> when any of them doesn't fit.
    /// </summary>
    Task<ResumeResult> ResumeAllAsync();

    /// <summary>Applies changed settings to the running engine; the only way settings reach it.</summary>
    Task ApplyOptionsAsync(EngineOptions options);

    /// <summary>
    /// Sets when finished torrents stop seeding. A torrent that reaches the goal is paused, and seeds on once
    /// the user resumes it.
    /// </summary>
    void SetSeedingGoal(SeedingGoal goal);

    /// <summary>
    /// Sets how many torrents may download and seed at once, and starts and stops torrents to match at once; the
    /// rest wait as Queued.
    /// </summary>
    Task SetRunLimitsAsync(RunLimits limits);
}
