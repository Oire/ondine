using MonoTorrent;
using MonoTorrent.Client;
using Serilog;
using static Oire.Ondine.Engine.EngineText;

namespace Oire.Ondine.Engine;

/// <summary>
/// The torrents, over one MonoTorrent <see cref="ClientEngine"/> built by <see cref="EngineBuilder"/>. Everything
/// the interface sees goes through Ondine's own records; nothing outside <c>Engine/</c> touches MonoTorrent.
/// </summary>
/// <remarks>
/// <para>
/// Every change (adding, pausing, resuming, removing, new settings, a magnet link's details arriving) runs
/// under one lock, so two changes never interleave and torrents added together are checked for disk space
/// one after another. Snapshots don't take that lock.
/// </para>
/// <para>
/// Events are raised on the thread the change happens on, outside the lock, so a handler may call back in.
/// </para>
/// </remarks>
internal sealed class TorrentService: ITorrentService, IAsyncDisposable {
    private static readonly ILogger Logger = Log.ForContext<TorrentService>();

    /// <summary>How long a torrent may take to stop before MonoTorrent gives up on its tracker announces.</summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    private readonly EngineBuilder _builder;
    private readonly ClientEngine _engine;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Lock _entriesLock = new();
    private readonly List<TorrentEntry> _entries = [];
    private bool _disposed;

    /// <param name="builder">Builds the engine and, later, its settings with the current bind address.</param>
    /// <param name="options">The engine options from the user's settings.</param>
    /// <param name="freeSpace">Where free disk space is read from.</param>
    public TorrentService(EngineBuilder builder, EngineOptions options, IFreeSpaceSource freeSpace) {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(freeSpace);
        DiskSpace = new DiskSpaceChecker(freeSpace, options.ReserveDiskSpace);
        _engine = builder.Build(options);
    }

    public event EventHandler<TorrentInfo>? TorrentAdded;

    public event EventHandler<TorrentInfo>? TorrentFinished;

    public event EventHandler<TorrentInfo>? TorrentFailed;

    /// <summary>The disk-space rules, on or off as "Reserve disk space when adding" says.</summary>
    internal DiskSpaceChecker DiskSpace { get; }

    /// <summary>The settings the engine runs with now.</summary>
    internal EngineSettings EngineSettings => _engine.Settings;

    public IReadOnlyList<TorrentInfo> GetSnapshot() {
        TorrentEntry[] entries;

        lock (_entriesLock) {
            entries = [.. _entries];
        }

        return [.. entries.Select(ToInfo)];
    }

    /// <summary>The entry of one torrent, or null when there's no torrent with that Id; for tests.</summary>
    internal TorrentEntry? EntryOf(string id) => Find(id);

    /// <summary>The snapshot of one torrent, or null when there's no torrent with that Id.</summary>
    internal TorrentInfo? GetInfo(string id) => Find(id) is { } entry ? ToInfo(entry) : null;

    public async Task<TorrentFileInfo> ReadTorrentFileAsync(string path) {
        var (torrent, reason) = await LoadTorrentAsync(path).ConfigureAwait(false);

        if (torrent is null) {
            return TorrentFileInfo.Invalid(reason!);
        }

        return new TorrentFileInfo {
            Name = torrent.Name,
            InfoHash = IdOf(torrent.InfoHashes),
            Files = [.. torrent.Files.Select((file, index) => new TorrentFileEntry(index, file.Path, file.Length))],
        };
    }

    public async Task<AddResult> AddMagnetAsync(string uri, string folder) {
        if (String.IsNullOrWhiteSpace(uri) || !MagnetLink.TryParse(uri.Trim(), out var link)) {
            return AddResult.Invalid(_("This isn't a valid magnet link."));
        }

        if (PrepareFolder(folder) is { } folderProblem) {
            return AddResult.Invalid(folderProblem);
        }

        var (result, added) = await AddAsync(
            link.InfoHashes,
            link.Name ?? "",
            () => _engine.AddAsync(link, folder),
            null
        ).ConfigureAwait(false);

        Raise(TorrentAdded, added);
        return result;
    }

    public async Task<AddResult> AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null) {
        var (torrent, reason) = await LoadTorrentAsync(path).ConfigureAwait(false);

        if (torrent is null) {
            return AddResult.Invalid(reason!);
        }

        if (PrepareFolder(folder) is { } folderProblem) {
            return AddResult.Invalid(folderProblem);
        }

        var (result, added) = await AddAsync(
            torrent.InfoHashes,
            torrent.Name,
            () => _engine.AddAsync(torrent, folder),
            skippedFiles
        ).ConfigureAwait(false);

        Raise(TorrentAdded, added);
        return result;
    }

    public async Task PauseAsync(string id) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(id) is { } entry) {
                await PauseLockedAsync(entry).ConfigureAwait(false);
            }
        } finally {
            _lock.Release();
        }
    }

    public async Task ResumeAsync(string id) {
        TorrentInfo? failed = null;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(id) is { } entry) {
                failed = await ResumeLockedAsync(entry).ConfigureAwait(false);
            }
        } finally {
            _lock.Release();
        }

        Raise(TorrentFailed, failed);
    }

    public async Task PauseAllAsync() {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            foreach (var entry in Entries()) {
                await PauseLockedAsync(entry).ConfigureAwait(false);
            }
        } finally {
            _lock.Release();
        }
    }

    public async Task ResumeAllAsync() {
        var failed = new List<TorrentInfo>();
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            foreach (var entry in Entries()) {
                if (await ResumeLockedAsync(entry).ConfigureAwait(false) is { } info) {
                    failed.Add(info);
                }
            }
        } finally {
            _lock.Release();
        }

        foreach (var info in failed) {
            Raise(TorrentFailed, info);
        }
    }

    public async Task RemoveAsync(string id, bool deleteFiles) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(id) is not { } entry) {
                return;
            }

            var manager = entry.Manager;
            await StopLockedAsync(manager).ConfigureAwait(false);
            Unregister(entry);
            await _engine.RemoveAsync(
                manager,
                deleteFiles ? RemoveMode.CacheDataAndDownloadedData : RemoveMode.CacheDataOnly
            ).ConfigureAwait(false);

            if (deleteFiles && manager.HasMetadata) {
                DeleteEmptyFolders(manager.ContainingDirectory, manager.SavePath);
            }

            Logger.Information("Removed torrent {Id}, files deleted: {DeleteFiles}", id, deleteFiles);
        } finally {
            _lock.Release();
        }
    }

    public async Task ApplyOptionsAsync(EngineOptions options) {
        ArgumentNullException.ThrowIfNull(options);
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            // Built with the bind address as it is now, so a port change while protected stays on the
            // VPN's address, and while blocked there's still no listener and no DHT.
            await _engine.UpdateSettingsAsync(_builder.CreateSettings(options)).ConfigureAwait(false);
            DiskSpace.Enabled = options.ReserveDiskSpace;
        } finally {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync() {
        if (_disposed) {
            return;
        }

        _disposed = true;

        foreach (var entry in Entries()) {
            entry.Manager.TorrentStateChanged -= OnTorrentStateChanged;
        }

        try {
            await _engine.StopAllAsync(StopTimeout).ConfigureAwait(false);
        } catch (Exception ex) when (ex is TorrentException or OperationCanceledException or IOException) {
            Logger.Warning(ex, "The torrents didn't stop cleanly");
        }

        _engine.Dispose();
        _lock.Dispose();
    }

    /// <summary>
    /// Handles one state change of a torrent: the space check when a magnet link's details arrive, and
    /// the finished and failed events.
    /// </summary>
    internal async Task HandleStateChangedAsync(TorrentEntry entry, TorrentState oldState, TorrentState newState) {
        // Metadata → Starting (or Hashing) is a magnet link's details arriving; Metadata → Stopping is a pause.
        var detailsArrived = oldState == TorrentState.Metadata
            && newState is not (TorrentState.Metadata or TorrentState.Stopping or TorrentState.Stopped)
            && newState != TorrentState.Error
            && entry.Manager.HasMetadata;

        if (detailsArrived) {
            Raise(TorrentFailed, await CheckArrivedMetadataAsync(entry).ConfigureAwait(false));
        }

        if (StatusMapper.IsFinish(oldState, newState)) {
            Logger.Information("Torrent {Id} finished downloading", entry.Id);
            Raise(TorrentFinished, ToInfo(entry));
        }

        if (newState == TorrentState.Error) {
            Logger.Warning(entry.Manager.Error?.Exception, "Torrent {Id} stopped with an error", entry.Id);
            Raise(TorrentFailed, ToInfo(entry));
        }
    }

    /// <summary>The bytes the wanted files of <paramref name="manager"/> still need on disk.</summary>
    internal static long BytesStillNeeded(TorrentManager manager) {
        if (!manager.HasMetadata) {
            return 0;
        }

        return DiskSpaceChecker.BytesStillNeeded(
            manager.Files
                .Where(file => file.Priority != Priority.DoNotDownload)
                .Select(file => (file.Length, OnDisk(file)))
        );
    }

    /// <summary>The Id of a torrent: its info hash in lower-case hexadecimal.</summary>
    internal static string IdOf(InfoHashes hashes) => hashes.V1OrV2.ToHex().ToLowerInvariant();

    private async Task<(AddResult Result, TorrentInfo? Added)> AddAsync(
        InfoHashes hashes,
        string name,
        Func<Task<TorrentManager>> add,
        IReadOnlySet<int>? skippedFiles
    ) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(hashes) is { } existing) {
                return (AddResult.AlreadyPresent(existing.Id, existing.Manager.Name), null);
            }

            TorrentManager manager;

            try {
                manager = await add().ConfigureAwait(false);
            } catch (Exception ex) when (ex is TorrentException or IOException or UnauthorizedAccessException) {
                Logger.Warning(ex, "Adding torrent {Name} failed", name);
                return (AddResult.Invalid(_("Can't add {0}: {1}", name, ex.Message)), null);
            }

            var entry = Register(manager);

            if (skippedFiles is { Count: > 0 } && manager.HasMetadata) {
                foreach (var index in skippedFiles.Where(index => index >= 0 && index < manager.Files.Count)) {
                    await manager.SetFilePriorityAsync(manager.Files[index], Priority.DoNotDownload).ConfigureAwait(false);
                }
            }

            if (CheckSpace(entry) is { } shortage) {
                Unregister(entry);
                await _engine.RemoveAsync(manager, RemoveMode.CacheDataOnly).ConfigureAwait(false);
                Logger.Information("Refused torrent {Id}: {Reason}", entry.Id, shortage.Describe());
                return (AddResult.NotEnoughSpace(manager.Name, shortage), null);
            }

            await manager.StartAsync().ConfigureAwait(false);
            Logger.Information("Added torrent {Id} to {Folder}", entry.Id, manager.SavePath);
            return (AddResult.Added(entry.Id, manager.Name), ToInfo(entry));
        } finally {
            _lock.Release();
        }
    }

    /// <summary>Stops a torrent for the user; it stays paused until resumed.</summary>
    private static async Task PauseLockedAsync(TorrentEntry entry) {
        entry.UserPaused = true;
        await StopLockedAsync(entry.Manager).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts a torrent the user resumes, checking its disk space again first.
    /// </summary>
    /// <returns>The torrent's snapshot when it was refused for lack of space, to raise as failed.</returns>
    private async Task<TorrentInfo?> ResumeLockedAsync(TorrentEntry entry) {
        var manager = entry.Manager;
        entry.UserPaused = false;

        if (manager.State is not (TorrentState.Stopped or TorrentState.Paused or TorrentState.Error)) {
            return null;
        }

        if (CheckSpace(entry) is { } shortage) {
            entry.NoSpaceError = shortage.Describe();
            Logger.Information("Resume of torrent {Id} refused: {Reason}", entry.Id, entry.NoSpaceError);
            return ToInfo(entry);
        }

        entry.NoSpaceError = null;

        if (manager.State == TorrentState.Error) {
            // Stopping clears MonoTorrent's error, so the torrent starts afresh.
            await manager.StopAsync(StopTimeout).ConfigureAwait(false);
        }

        await manager.StartAsync().ConfigureAwait(false);
        return null;
    }

    /// <summary>
    /// Checks a magnet link whose details just arrived, and stops it with the lack-of-space error when it
    /// doesn't fit.
    /// </summary>
    /// <returns>The torrent's snapshot when it was stopped, to raise as failed.</returns>
    private async Task<TorrentInfo?> CheckArrivedMetadataAsync(TorrentEntry entry) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(entry.Id) != entry || CheckSpace(entry) is not { } shortage) {
                return null;
            }

            entry.NoSpaceError = shortage.Describe();
            Logger.Information("Stopped torrent {Id}: {Reason}", entry.Id, entry.NoSpaceError);
            await StopLockedAsync(entry.Manager).ConfigureAwait(false);
            return ToInfo(entry);
        } finally {
            _lock.Release();
        }
    }

    /// <summary>
    /// Whether <paramref name="entry"/> fits on its drive, after what the other torrents Ondine means to run
    /// on the same drive still need. Torrents whose details aren't known yet always fit.
    /// </summary>
    private DiskSpaceShortage? CheckSpace(TorrentEntry entry) {
        var manager = entry.Manager;

        if (!DiskSpace.Enabled || !manager.HasMetadata) {
            return null;
        }

        var drive = DiskSpaceChecker.DriveOf(manager.SavePath);
        var reserved = Entries()
            .Where(other => other != entry && other.WantsToRun && other.Manager.HasMetadata)
            .Where(other => DiskSpaceChecker.DriveOf(other.Manager.SavePath).Equals(drive, StringComparison.OrdinalIgnoreCase))
            .Sum(other => BytesStillNeeded(other.Manager));

        return DiskSpace.Check(manager.SavePath, BytesStillNeeded(manager), reserved);
    }

    private static async Task StopLockedAsync(TorrentManager manager) {
        if (manager.State is TorrentState.Stopped or TorrentState.Stopping) {
            return;
        }

        await manager.StopAsync(StopTimeout).ConfigureAwait(false);
    }

    private TorrentEntry Register(TorrentManager manager) {
        var entry = new TorrentEntry(IdOf(manager.InfoHashes), manager, DateTimeOffset.UtcNow);
        manager.TorrentStateChanged += OnTorrentStateChanged;

        lock (_entriesLock) {
            _entries.Add(entry);
        }

        return entry;
    }

    private void Unregister(TorrentEntry entry) {
        entry.Manager.TorrentStateChanged -= OnTorrentStateChanged;

        lock (_entriesLock) {
            _entries.Remove(entry);
        }
    }

    // An event handler, so async void; nothing may escape it, or the process ends.
    private async void OnTorrentStateChanged(object? sender, TorrentStateChangedEventArgs e) {
        try {
            if (FindByManager(e.TorrentManager) is { } entry) {
                await HandleStateChangedAsync(entry, e.OldState, e.NewState).ConfigureAwait(false);
            }
        } catch (Exception ex) {
            Logger.Error(ex, "Handling a torrent state change failed");
        }
    }

    private TorrentEntry[] Entries() {
        lock (_entriesLock) {
            return [.. _entries];
        }
    }

    private TorrentEntry? Find(string id) {
        lock (_entriesLock) {
            return _entries.Find(entry => String.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
        }
    }

    private TorrentEntry? Find(InfoHashes hashes) {
        lock (_entriesLock) {
            return _entries.Find(entry => SameTorrent(entry.Manager.InfoHashes, hashes));
        }
    }

    private TorrentEntry? FindByManager(TorrentManager manager) {
        lock (_entriesLock) {
            return _entries.Find(entry => entry.Manager == manager);
        }
    }

    /// <summary>Whether two sets of info hashes name the same torrent: they share a v1 or a v2 hash.</summary>
    private static bool SameTorrent(InfoHashes a, InfoHashes b) =>
        (a.V1 is not null && a.V1 == b.V1) || (a.V2 is not null && a.V2 == b.V2);

    private void Raise(EventHandler<TorrentInfo>? handler, TorrentInfo? info) {
        if (info is not null) {
            handler?.Invoke(this, info);
        }
    }

    private static TorrentInfo ToInfo(TorrentEntry entry) {
        var manager = entry.Manager;
        var wanted = manager.HasMetadata
            ? manager.Files.Where(file => file.Priority != Priority.DoNotDownload).ToArray()
            : [];
        var size = wanted.Sum(file => file.Length);
        var remaining = wanted.Sum(file => Math.Max(file.Length - file.BytesDownloaded(), 0));
        var complete = manager.HasMetadata && remaining == 0;
        var status = StatusMapper.Map(manager.State, entry.NoSpaceError);
        var (seedsTotal, peersTotal) = SwarmTotals(manager);

        return new TorrentInfo {
            Id = entry.Id,
            Name = manager.Name,
            Status = status,
            Progress = complete ? 1 : Math.Clamp(manager.PartialProgress / 100, 0, 1),
            IsComplete = complete,
            Size = size,
            DownloadRate = manager.Monitor.DownloadRate,
            UploadRate = manager.Monitor.UploadRate,
            SeedsConnected = manager.Peers.Seeds,
            SeedsTotal = seedsTotal,
            PeersConnected = manager.Peers.Leechs,
            PeersTotal = peersTotal,
            TimeLeft = manager.HasMetadata ? StatusMapper.TimeLeft(remaining, manager.Monitor.DownloadRate) : null,
            Ratio = StatusMapper.Ratio(
                manager.Monitor.DataBytesSent,
                manager.Monitor.DataBytesReceived,
                size,
                complete
            ),
            SavePath = manager.SavePath,
            ErrorText = StatusMapper.ErrorText(status, manager.Error, entry.NoSpaceError),
        };
    }

    /// <summary>The swarm's seeds and peers from the trackers' last scrapes: the largest any tier reported.</summary>
    private static (int? Seeds, int? Peers) SwarmTotals(TorrentManager manager) {
        int? seeds = null;
        int? peers = null;

        foreach (var tier in manager.TrackerManager.Tiers) {
            foreach (var info in tier.ScrapeInfo.Values) {
                seeds = Math.Max(seeds ?? 0, info.Complete);
                peers = Math.Max(peers ?? 0, info.Incomplete);
            }
        }

        return (seeds, peers);
    }

    /// <summary>What of a file is already on disk at its path; it counts as reserved space.</summary>
    private static long OnDisk(ITorrentManagerFile file) {
        try {
            var info = new FileInfo(file.FullPath);
            return info.Exists ? info.Length : 0;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
            return 0;
        }
    }

    /// <summary>
    /// Makes sure <paramref name="folder"/> exists, creating it when it's missing.
    /// </summary>
    /// <returns>Null when it can be used, or why it can't, in plain words.</returns>
    private static string? PrepareFolder(string folder) {
        if (String.IsNullOrWhiteSpace(folder)) {
            return _("No download folder was given.");
        }

        try {
            Directory.CreateDirectory(Path.GetFullPath(folder));
            return null;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                                         or NotSupportedException) {
            Logger.Warning(ex, "The download folder {Folder} can't be used", folder);
            return _("Can't use the folder {0}.", folder);
        }
    }

    /// <summary>Reads a torrent file; a file that can't be read gives a reason instead.</summary>
    private static async Task<(Torrent? Torrent, string? Reason)> LoadTorrentAsync(string path) {
        if (String.IsNullOrWhiteSpace(path)) {
            return (null, _("No torrent file was given."));
        }

        var name = Path.GetFileName(path);

        try {
            var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            return (Torrent.Load(bytes), null);
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
            return (null, _("The file {0} wasn't found.", name));
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Logger.Warning(ex, "Can't read the torrent file {Path}", path);
            return (null, _("Can't read the file {0}.", name));
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            Logger.Information(ex, "{Path} isn't a valid torrent file", path);
            return (null, _("{0} isn't a valid torrent file.", name));
        }
    }

    /// <summary>
    /// After a torrent's files are deleted, removes the folders they leave empty inside its own folder,
    /// never <paramref name="savePath"/> itself.
    /// </summary>
    private static void DeleteEmptyFolders(string containingDirectory, string savePath) {
        if (String.IsNullOrEmpty(containingDirectory)
            || String.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(containingDirectory)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(savePath)),
                StringComparison.OrdinalIgnoreCase
            )
            || !Directory.Exists(containingDirectory)) {
            return;
        }

        try {
            foreach (var folder in Directory.EnumerateDirectories(containingDirectory, "*", SearchOption.AllDirectories)
                         .OrderByDescending(folder => folder.Length)) {
                if (!Directory.EnumerateFileSystemEntries(folder).Any()) {
                    Directory.Delete(folder);
                }
            }

            if (!Directory.EnumerateFileSystemEntries(containingDirectory).Any()) {
                Directory.Delete(containingDirectory);
            }
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Logger.Warning(ex, "Couldn't remove the empty folders in {Folder}", containingDirectory);
        }
    }
}
