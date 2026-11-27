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
/// Every change (adding, pausing, resuming, removing, new settings, a magnet link's details arriving, a
/// seeding goal reached) runs under one lock, so two changes never interleave and torrents added together are
/// checked for disk space one after another. Snapshots don't take that lock.
/// </para>
/// <para>
/// The list is kept in <see cref="TorrentStorageService"/>: saved on every add, remove, pause or resume, every
/// five minutes, and on exit, with each torrent's cumulative totals.
/// </para>
/// <para>
/// Events are raised on the thread the change happens on, outside the lock, so a handler may call back in.
/// </para>
/// </remarks>
internal sealed class TorrentService: ITorrentService, IAsyncDisposable {
    /// <summary>How often seeding goals are checked.</summary>
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>How many <see cref="CheckInterval"/>s pass between two timed saves: five minutes.</summary>
    internal const int ChecksPerSave = 5;

    private static readonly ILogger Logger = Log.ForContext<TorrentService>();

    /// <summary>How long a torrent may take to stop before MonoTorrent gives up on its tracker announces.</summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    private readonly EngineBuilder _builder;
    private readonly ClientEngine _engine;
    private readonly TorrentStorageService _storage;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Lock _entriesLock = new();
    private readonly List<TorrentEntry> _entries = [];
    private volatile SeedingGoal _seedingGoal = SeedingGoal.Never;
    private int _checks;
    private volatile bool _disposed;

    /// <param name="builder">Builds the engine and, later, its settings with the current bind address.</param>
    /// <param name="options">The engine options from the user's settings.</param>
    /// <param name="freeSpace">Where free disk space is read from.</param>
    /// <param name="storage">Where the torrent list, the <c>.torrent</c> copies and the cache are kept.</param>
    /// <param name="time">The clock for seeding time and the timed checks; the system's when null.</param>
    public TorrentService(
        EngineBuilder builder,
        EngineOptions options,
        IFreeSpaceSource freeSpace,
        TorrentStorageService storage,
        TimeProvider? time = null
    ) {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(freeSpace);
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _time = time ?? TimeProvider.System;
        DiskSpace = new DiskSpaceChecker(freeSpace, options.ReserveDiskSpace);
        _engine = builder.Build(options);
        _timer = _time.CreateTimer(OnTimer, null, CheckInterval, CheckInterval);
    }

    public event EventHandler<TorrentInfo>? TorrentAdded;

    public event EventHandler<TorrentInfo>? TorrentFinished;

    public event EventHandler<TorrentInfo>? TorrentFailed;

    /// <summary>The disk-space rules, on or off as "Reserve disk space when adding" says.</summary>
    internal DiskSpaceChecker DiskSpace { get; }

    /// <summary>The settings the engine runs with now.</summary>
    internal EngineSettings EngineSettings => _engine.Settings;

    /// <summary>The seeding goal in force.</summary>
    internal SeedingGoal SeedingGoal => _seedingGoal;

    private DateTimeOffset Now => _time.GetUtcNow();

    public IReadOnlyList<TorrentInfo> GetSnapshot() => [.. Entries().Select(ToInfo)];

    /// <summary>The entry of one torrent, or null when there's no torrent with that Id; for tests.</summary>
    internal TorrentEntry? EntryOf(string id) => Find(id);

    /// <summary>The snapshot of one torrent, or null when there's no torrent with that Id.</summary>
    internal TorrentInfo? GetInfo(string id) => Find(id) is { } entry ? ToInfo(entry) : null;

    /// <summary>
    /// Adds the torrents of the last session from <see cref="TorrentStorageService"/>, in the order they were
    /// added, with their holds and totals, and starts those nothing holds. A torrent that no longer fits on its
    /// drive stays stopped with the lack-of-space error, and <see cref="TorrentFailed"/> is raised for it.
    /// </summary>
    public async Task RestoreAsync() {
        var failed = new List<TorrentInfo>();
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            foreach (var stored in _storage.Load()) {
                if (await RestoreLockedAsync(stored).ConfigureAwait(false) is { } info) {
                    failed.Add(info);
                }
            }

            SaveLocked();
        } finally {
            _lock.Release();
        }

        foreach (var info in failed) {
            Raise(TorrentFailed, info);
        }
    }

    public async Task<TorrentFileInfo> ReadTorrentFileAsync(string path) {
        var (torrent, _, reason) = await LoadTorrentAsync(path).ConfigureAwait(false);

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

        var source = TorrentSource.FromMagnet(uri.Trim());
        var (result, added) = await AddAsync(
            link.InfoHashes,
            link.Name ?? "",
            () => _engine.AddAsync(link, folder),
            null,
            _ => source
        ).ConfigureAwait(false);

        Raise(TorrentAdded, added);
        return result;
    }

    public async Task<AddResult> AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null) {
        var (torrent, contents, reason) = await LoadTorrentAsync(path).ConfigureAwait(false);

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
            skippedFiles,
            id => _storage.StoreTorrentFile(id, contents!)
        ).ConfigureAwait(false);

        Raise(TorrentAdded, added);
        return result;
    }

    public async Task PauseAsync(string id) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(id) is { } entry) {
                await PauseLockedAsync(entry).ConfigureAwait(false);
                SaveLocked();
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
                SaveLocked();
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

            SaveLocked();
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

            SaveLocked();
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
            await StopLockedAsync(entry).ConfigureAwait(false);
            Unregister(entry);
            await _engine.RemoveAsync(
                manager,
                deleteFiles ? RemoveMode.CacheDataAndDownloadedData : RemoveMode.CacheDataOnly
            ).ConfigureAwait(false);

            if (deleteFiles && manager.HasMetadata) {
                DeleteEmptyFolders(manager.ContainingDirectory, manager.SavePath);
            }

            // The .torrent copy and every cache entry go, whether or not the downloaded files do.
            _storage.Delete(entry.Id, manager.InfoHashes);
            SaveLocked();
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

    public void SetSeedingGoal(SeedingGoal goal) {
        _seedingGoal = goal ?? throw new ArgumentNullException(nameof(goal));
        Logger.Information("Seeding goal: {Goal}", goal);
    }

    public async ValueTask DisposeAsync() {
        if (_disposed) {
            return;
        }

        await _timer.DisposeAsync().ConfigureAwait(false);
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            _disposed = true;
            var now = Now;

            // Folded before stopping: MonoTorrent sets a torrent's byte counters back to zero when it stops.
            foreach (var entry in Entries()) {
                entry.Manager.TorrentStateChanged -= OnTorrentStateChanged;
                entry.Fold(now);
            }

            try {
                await _engine.StopAllAsync(StopTimeout).ConfigureAwait(false);
            } catch (Exception ex) when (ex is TorrentException or OperationCanceledException or IOException) {
                Logger.Warning(ex, "The torrents didn't stop cleanly");
            }

            SaveLocked();
            _engine.Dispose();
        } finally {
            _lock.Release();
        }

        _lock.Dispose();
    }

    /// <summary>
    /// Stops every seeding torrent that has reached the seeding goal. It shows Paused and stays stopped after a
    /// restart, until the user resumes it. Runs once a minute; tests call it directly.
    /// </summary>
    internal async Task CheckSeedingGoalsAsync() {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            var goal = _seedingGoal;
            var now = Now;
            var stopped = false;

            foreach (var entry in Entries()) {
                entry.Fold(now);

                if (goal.Kind == SeedingGoalKind.Never || entry.ResumedPastGoal
                    || entry.Manager.State != TorrentState.Seeding || !HasReached(goal, entry, now)) {
                    continue;
                }

                entry.UserPaused = true;
                await StopLockedAsync(entry).ConfigureAwait(false);
                Logger.Information("Torrent {Id} reached its seeding goal and stopped", entry.Id);
                stopped = true;
            }

            if (stopped) {
                SaveLocked();
            }
        } finally {
            _lock.Release();
        }
    }

    /// <summary>Saves the list with the totals up to now; the five-minute save, and for tests.</summary>
    internal async Task SaveAsync() {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (!_disposed) {
                SaveLocked();
            }
        } finally {
            _lock.Release();
        }
    }

    /// <summary>
    /// Handles one state change of a torrent: the totals, the space check when a magnet link's details arrive,
    /// and the finished and failed events.
    /// </summary>
    internal async Task HandleStateChangedAsync(TorrentEntry entry, TorrentState oldState, TorrentState newState) {
        // Seeding time starts and ends with these changes, and a stop is about to reset the byte counters.
        entry.Fold(Now);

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

    /// <param name="hashes">The torrent's info hashes, to find a duplicate.</param>
    /// <param name="name">The torrent's name, for messages.</param>
    /// <param name="add">Adds it to the engine.</param>
    /// <param name="skippedFiles">The indexes of the files not to download.</param>
    /// <param name="source">
    /// Where it comes from, given its Id; called once it's accepted, so a <c>.torrent</c> copy is kept only for
    /// a torrent that's added.
    /// </param>
    private async Task<(AddResult Result, TorrentInfo? Added)> AddAsync(
        InfoHashes hashes,
        string name,
        Func<Task<TorrentManager>> add,
        IReadOnlySet<int>? skippedFiles,
        Func<string, TorrentSource> source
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

            var skipped = await SkipFilesAsync(manager, skippedFiles ?? new HashSet<int>()).ConfigureAwait(false);
            var id = IdOf(manager.InfoHashes);

            if (CheckSpace(manager) is { } shortage) {
                await _engine.RemoveAsync(manager, RemoveMode.CacheDataOnly).ConfigureAwait(false);
                Logger.Information("Refused torrent {Id}: {Reason}", id, shortage.Describe());
                return (AddResult.NotEnoughSpace(manager.Name, shortage), null);
            }

            TorrentSource kept;

            try {
                kept = source(id);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                Logger.Warning(ex, "Couldn't keep a copy of torrent {Id}", id);
                await _engine.RemoveAsync(manager, RemoveMode.CacheDataOnly).ConfigureAwait(false);
                return (AddResult.Invalid(_("Can't add {0}: {1}", name, ex.Message)), null);
            }

            var entry = Register(manager, kept, Now, skipped, new TransferTotals());
            await manager.StartAsync().ConfigureAwait(false);
            SaveLocked();
            Logger.Information("Added torrent {Id} to {Folder}", entry.Id, manager.SavePath);
            return (AddResult.Added(entry.Id, manager.Name), ToInfo(entry));
        } finally {
            _lock.Release();
        }
    }

    /// <summary>
    /// Adds one torrent of the last session to the engine, with its holds and totals, and starts it when
    /// nothing holds it.
    /// </summary>
    /// <returns>The torrent's snapshot when it was held for lack of space, to raise as failed.</returns>
    private async Task<TorrentInfo?> RestoreLockedAsync(StoredTorrent stored) {
        var source = stored.Source!;
        TorrentManager manager;

        try {
            if (source.Kind == TorrentSourceKind.Magnet) {
                if (!MagnetLink.TryParse(source.Value, out var link)) {
                    Logger.Warning("Skipped stored torrent {Id}: its magnet link isn't valid", stored.Id);
                    return null;
                }

                if (Find(link.InfoHashes) is not null) {
                    return null;
                }

                manager = await _engine.AddAsync(link, stored.SaveFolder).ConfigureAwait(false);
            } else {
                var (torrent, _, reason) = await LoadTorrentAsync(_storage.PathOf(source)).ConfigureAwait(false);

                if (torrent is null) {
                    Logger.Warning("Skipped stored torrent {Id}: {Reason}", stored.Id, reason);
                    return null;
                }

                if (Find(torrent.InfoHashes) is not null) {
                    return null;
                }

                manager = await _engine.AddAsync(torrent, stored.SaveFolder).ConfigureAwait(false);
            }
        } catch (Exception ex) when (ex is TorrentException or IOException or UnauthorizedAccessException
                                         or ArgumentException) {
            Logger.Warning(ex, "Couldn't restore torrent {Id}", stored.Id);
            return null;
        }

        var skipped = await SkipFilesAsync(manager, stored.SkippedFiles.ToHashSet()).ConfigureAwait(false);
        var totals = new TransferTotals(
            stored.UploadedBytes,
            stored.DownloadedBytes,
            TimeSpan.FromSeconds(Math.Max(stored.SeedingSeconds, 0))
        );
        var entry = Register(manager, source, AsUtc(stored.Added), skipped, totals);
        entry.UserPaused = stored.UserPaused;
        entry.PausedByBlock = stored.PausedByBlock;
        entry.PausedByMetered = stored.PausedByMetered;
        entry.NoSpaceError = stored.NoSpaceError;
        entry.ResumedPastGoal = stored.ResumedPastGoal;

        if (entry.IsHeld) {
            return null;
        }

        // A torrent restored from the cache is checked too, so it can't fill the drive.
        if (CheckSpace(manager) is { } shortage) {
            entry.NoSpaceError = shortage.Describe();
            Logger.Information("Restored torrent {Id} not started: {Reason}", entry.Id, entry.NoSpaceError);
            return ToInfo(entry);
        }

        await manager.StartAsync().ConfigureAwait(false);
        return null;
    }

    /// <summary>
    /// Gives the files in <paramref name="indexes"/> <see cref="Priority.DoNotDownload"/>, when the details are
    /// known.
    /// </summary>
    /// <returns>The indexes that name a file of the torrent, in order, to keep.</returns>
    private static async Task<IReadOnlyList<int>> SkipFilesAsync(TorrentManager manager, IReadOnlySet<int> indexes) {
        if (indexes.Count == 0 || !manager.HasMetadata) {
            return [.. indexes.Order()];
        }

        var valid = indexes.Where(index => index >= 0 && index < manager.Files.Count).Order().ToArray();

        foreach (var index in valid) {
            await manager.SetFilePriorityAsync(manager.Files[index], Priority.DoNotDownload).ConfigureAwait(false);
        }

        return valid;
    }

    /// <summary>Stops a torrent for the user; it stays paused until resumed.</summary>
    private async Task PauseLockedAsync(TorrentEntry entry) {
        entry.UserPaused = true;
        await StopLockedAsync(entry).ConfigureAwait(false);
    }

    /// <summary>
    /// Starts a torrent the user resumes, checking its disk space again first. A torrent past its seeding goal
    /// seeds on: the goal doesn't stop it again.
    /// </summary>
    /// <returns>The torrent's snapshot when it was refused for lack of space, to raise as failed.</returns>
    private async Task<TorrentInfo?> ResumeLockedAsync(TorrentEntry entry) {
        var manager = entry.Manager;
        var now = Now;
        entry.Fold(now);
        entry.UserPaused = false;

        if (manager.State is not (TorrentState.Stopped or TorrentState.Paused or TorrentState.Error)) {
            return null;
        }

        if (CheckSpace(manager) is { } shortage) {
            entry.NoSpaceError = shortage.Describe();
            Logger.Information("Resume of torrent {Id} refused: {Reason}", entry.Id, entry.NoSpaceError);
            return ToInfo(entry);
        }

        entry.NoSpaceError = null;

        if (_seedingGoal.Kind != SeedingGoalKind.Never && HasReached(_seedingGoal, entry, now)) {
            entry.ResumedPastGoal = true;
        }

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
            if (_disposed || Find(entry.Id) != entry || CheckSpace(entry.Manager) is not { } shortage) {
                return null;
            }

            entry.NoSpaceError = shortage.Describe();
            Logger.Information("Stopped torrent {Id}: {Reason}", entry.Id, entry.NoSpaceError);
            await StopLockedAsync(entry).ConfigureAwait(false);
            SaveLocked();
            return ToInfo(entry);
        } finally {
            _lock.Release();
        }
    }

    /// <summary>
    /// Whether <paramref name="manager"/>'s torrent fits on its drive, after what the other torrents Ondine
    /// means to run on the same drive still need. Torrents whose details aren't known yet always fit.
    /// </summary>
    private DiskSpaceShortage? CheckSpace(TorrentManager manager) {
        if (!DiskSpace.Enabled || !manager.HasMetadata) {
            return null;
        }

        var drive = DiskSpaceChecker.DriveOf(manager.SavePath);
        var reserved = Entries()
            .Where(other => other.Manager != manager && other.WantsToRun && other.Manager.HasMetadata)
            .Where(other => DiskSpaceChecker.DriveOf(other.Manager.SavePath).Equals(drive, StringComparison.OrdinalIgnoreCase))
            .Sum(other => BytesStillNeeded(other.Manager));

        return DiskSpace.Check(manager.SavePath, BytesStillNeeded(manager), reserved);
    }

    /// <summary>Whether <paramref name="entry"/> has reached <paramref name="goal"/> on its cumulative totals.</summary>
    private static bool HasReached(SeedingGoal goal, TorrentEntry entry, DateTimeOffset now) {
        var (uploaded, downloaded, seedingTime) = entry.CurrentTotals(now);
        var (size, remaining) = Wanted(entry.Manager);
        var complete = entry.Manager.HasMetadata && remaining == 0;

        return complete && goal.IsReachedBy(StatusMapper.Ratio(uploaded, downloaded, size, complete), seedingTime);
    }

    /// <summary>Stops a torrent, folding its totals first: MonoTorrent resets its byte counters when it stops.</summary>
    /// <remarks>
    /// MonoTorrent writes a torrent's fast-resume file without waiting each time the torrent starts downloading or
    /// seeding, and again at the end of a stop. A stop right after a start can find that first write still going,
    /// and its own write then fails with an <see cref="IOException"/> although the torrent has stopped. The stop
    /// stands: the file on disk was written a moment ago, and at worst the next start checks the data again.
    /// </remarks>
    private async Task StopLockedAsync(TorrentEntry entry) {
        var manager = entry.Manager;

        if (manager.State is TorrentState.Stopped or TorrentState.Stopping) {
            return;
        }

        entry.Fold(Now);

        try {
            await manager.StopAsync(StopTimeout).ConfigureAwait(false);
        } catch (IOException ex) when (manager.State == TorrentState.Stopped) {
            Logger.Warning(ex, "Torrent {Id} stopped, but its fast-resume data wasn't written", entry.Id);
        }
    }

    /// <summary>Writes the list with every torrent's totals folded up to now. Called under the lock.</summary>
    private void SaveLocked() {
        var now = Now;
        _storage.Save(Entries().Select(entry => entry.ToStored(now)));
    }

    private TorrentEntry Register(
        TorrentManager manager,
        TorrentSource source,
        DateTimeOffset added,
        IReadOnlyList<int> skippedFiles,
        TransferTotals totals
    ) {
        var entry = new TorrentEntry(IdOf(manager.InfoHashes), manager, source, added, skippedFiles, totals);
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

    // The timer's callback, so async void; nothing may escape it, or the process ends.
    private async void OnTimer(object? state) {
        try {
            var check = Interlocked.Increment(ref _checks);
            await CheckSeedingGoalsAsync().ConfigureAwait(false);

            if (check % ChecksPerSave == 0) {
                await SaveAsync().ConfigureAwait(false);
            }
        } catch (ObjectDisposedException) {
            // The service was disposed while the check waited; the exit path saved the list.
        } catch (Exception ex) {
            Logger.Error(ex, "The timed check of the torrents failed");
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

    private TorrentInfo ToInfo(TorrentEntry entry) {
        var manager = entry.Manager;
        var (size, remaining) = Wanted(manager);
        var complete = manager.HasMetadata && remaining == 0;
        var status = StatusMapper.Map(manager.State, entry.NoSpaceError);
        var (seedsTotal, peersTotal) = SwarmTotals(manager);
        var (uploaded, downloaded, _) = entry.CurrentTotals(Now);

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
            Ratio = StatusMapper.Ratio(uploaded, downloaded, size, complete),
            SavePath = manager.SavePath,
            ErrorText = StatusMapper.ErrorText(status, manager.Error, entry.NoSpaceError),
        };
    }

    /// <summary>The size of the wanted files and the bytes of them still missing; both 0 without details.</summary>
    private static (long Size, long Remaining) Wanted(TorrentManager manager) {
        if (!manager.HasMetadata) {
            return (0, 0);
        }

        var wanted = manager.Files.Where(file => file.Priority != Priority.DoNotDownload).ToArray();
        return (
            wanted.Sum(file => file.Length),
            wanted.Sum(file => Math.Max(file.Length - file.BytesDownloaded(), 0))
        );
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

    /// <summary>A stored time as UTC; one without a zone is taken as UTC.</summary>
    private static DateTimeOffset AsUtc(DateTime time) => time.Kind switch {
        DateTimeKind.Local => new DateTimeOffset(time.ToUniversalTime(), TimeSpan.Zero),
        _ => new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc), TimeSpan.Zero),
    };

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

    /// <summary>Reads a torrent file and its bytes; a file that can't be read gives a reason instead.</summary>
    private static async Task<(Torrent? Torrent, byte[]? Contents, string? Reason)> LoadTorrentAsync(string path) {
        if (String.IsNullOrWhiteSpace(path)) {
            return (null, null, _("No torrent file was given."));
        }

        var name = Path.GetFileName(path);

        try {
            var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            return (Torrent.Load(bytes), bytes, null);
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
            return (null, null, _("The file {0} wasn't found.", name));
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Logger.Warning(ex, "Can't read the torrent file {Path}", path);
            return (null, null, _("Can't read the file {0}.", name));
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            Logger.Information(ex, "{Path} isn't a valid torrent file", path);
            return (null, null, _("{0} isn't a valid torrent file.", name));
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
