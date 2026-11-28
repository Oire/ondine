using System.Net;
using MonoTorrent;
using MonoTorrent.Client;
using Oire.Ondine.Engine.Binding;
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
/// Ondine decides what runs: each torrent has its <see cref="TorrentHolds"/>, and after every change (an add,
/// a removal, a pause or resume, a torrent finishing or failing, a hold set or cleared, new limits)
/// <see cref="RunPlanner"/> plans again and the torrents are started and stopped to match. Those its group has
/// no slot for wait as Queued.
/// </para>
/// <para>
/// Nothing starts until the kill switch calls <see cref="StartAsync"/>, and nothing starts while
/// <see cref="BindAddress"/> is blocked, which is exactly while the kill switch is: a torrent that would start
/// then goes into the block set instead (the <see cref="TorrentHolds.Vpn"/> hold), persisted as
/// <c>pausedByBlock</c>, and shows Blocked by VPN.
/// </para>
/// <para>
/// Events are raised on the thread the change happens on, outside the lock, so a handler may call back in.
/// </para>
/// </remarks>
internal sealed class TorrentService: ITorrentService, IEngineControl, IMeteredControl, IAsyncDisposable {
    /// <summary>How often seeding goals are checked.</summary>
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>How many <see cref="CheckInterval"/>s pass between two timed saves: five minutes.</summary>
    internal const int ChecksPerSave = 5;

    private static readonly ILogger Logger = Log.ForContext<TorrentService>();

    /// <summary>How long a torrent may take to stop before MonoTorrent gives up on its tracker announces.</summary>
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How many times a stop is tried when a start that is still finishing undoes it.</summary>
    private const int StopAttempts = 3;

    /// <summary>How long a stop that a finishing start undid waits for it to settle before it's made again.</summary>
    private static readonly TimeSpan StopRetryDelay = TimeSpan.FromMilliseconds(50);

    private readonly EngineBuilder _builder;
    private readonly ClientEngine _engine;
    private readonly TorrentStorageService _storage;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Lock _entriesLock = new();
    private readonly List<TorrentEntry> _entries = [];
    private volatile SeedingGoal _seedingGoal = SeedingGoal.Never;
    private volatile EngineOptions _options;
    private volatile RunLimits _limits = RunLimits.None;
    private int _checks;
    private volatile bool _started;
    private volatile bool _disposed;

    // Only read and written under the lock.
    private bool _meteredHold;
    private long _resumes;

    // The stored torrents this session couldn't restore, for whatever reason: written back with the list as they
    // were, so a torrent that can't come back now isn't erased for good. Only read and written under the lock.
    private readonly List<StoredTorrent> _unrestored = [];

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
        _options = options;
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

    /// <summary>Whether <see cref="StartAsync"/> has run.</summary>
    internal bool IsStarted => _started;

    /// <summary>The active-torrent limits in force.</summary>
    internal RunLimits RunLimits => _limits;

    /// <summary>
    /// Called with each stored torrent before it's restored, so tests can make a restore fail in ways the engine
    /// alone can't be made to.
    /// </summary>
    internal Func<StoredTorrent, Task>? Restoring { get; set; }

    /// <summary>Called with each torrent <see cref="StopForBlockAsync"/> is about to stop; for tests.</summary>
    internal Action<TorrentEntry>? StoppingForBlock { get; set; }

    /// <summary>
    /// How a torrent is stopped: <see cref="TorrentManager.StopAsync(TimeSpan)"/>. Tests put MonoTorrent's stop
    /// races in its place, which timing alone can't make happen every time.
    /// </summary>
    internal Func<TorrentManager, TimeSpan, Task> StopManager { get; set; } =
        static (manager, timeout) => manager.StopAsync(timeout);

    /// <summary>
    /// Whether the kill switch is blocking. <see cref="BindAddress"/> is blocked exactly while it is, so the
    /// answer is read from there, at the moment it's needed.
    /// </summary>
    private bool IsBlocked => _builder.BindAddress.Mode == BindMode.Blocked;

    private DateTimeOffset Now => _time.GetUtcNow();

    public IReadOnlyList<TorrentInfo> GetSnapshot() => [.. Entries().Select(ToInfo)];

    /// <summary>The entry of one torrent, or null when there's no torrent with that Id; for tests.</summary>
    internal TorrentEntry? EntryOf(string id) => Find(id);

    /// <summary>The snapshot of one torrent, or null when there's no torrent with that Id.</summary>
    internal TorrentInfo? GetInfo(string id) => Find(id) is { } entry ? ToInfo(entry) : null;

    /// <summary>
    /// Adds the torrents of the last session from <see cref="TorrentStorageService"/>, in the order they were
    /// added, with their holds and totals, without starting any: <see cref="StartAsync"/> starts them. Should it
    /// have run already, the restored torrents are started as it starts them.
    /// </summary>
    /// <remarks>
    /// One torrent that fails to come back, whatever the reason, is skipped and the others are restored; it's kept
    /// in the list as it was, so the next start tries it again. A list that can't be read at all is never written
    /// over in this session, and this throws, so the user can be told.
    /// </remarks>
    public async Task RestoreAsync() {
        List<TorrentInfo> failed = [];
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            IReadOnlyList<StoredTorrent> list;

            try {
                list = _storage.Load();
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                // Nothing came back, so saving now would write an empty list over the torrents.
                _storage.BlockSaves();
                Logger.Error(ex, "The torrent list couldn't be read; it won't be overwritten");
                throw;
            }

            foreach (var stored in list) {
                TorrentEntry? entry;

                try {
                    entry = await RestoreLockedAsync(stored).ConfigureAwait(false);
                } catch (Exception ex) when (ex is not OutOfMemoryException) {
                    Logger.Warning(ex, "Couldn't restore torrent {Id}; it's kept in the list", stored.Id);
                    _unrestored.Add(stored);
                    continue;
                }

                if (entry is null) {
                    continue;
                }

                if (_meteredHold && entry.WantsToRun) {
                    entry.PausedByMetered = true;
                }

                // Before the first start, or while blocked, it waits in the block set with the others, as an added
                // torrent does, so it shows as Blocked by VPN rather than Paused; the first start sorts it out.
                // After the first start, unblocked, it's out of the block set.
                entry.PausedByBlock = (!_started || IsBlocked) && entry.WantsToRun;
            }

            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
    }

    public Task<TorrentDetails?> GetDetailsAsync(string id) {
        ArgumentNullException.ThrowIfNull(id);
        return Task.FromResult(Find(id) is { } entry ? DetailsMapper.Details(entry) : null);
    }

    public async Task<IReadOnlyList<PeerDetails>> GetPeersAsync(string id) {
        ArgumentNullException.ThrowIfNull(id);
        if (_disposed || Find(id) is not { } entry) {
            return [];
        }

        try {
            return DetailsMapper.Peers(await entry.Manager.GetPeersAsync().ConfigureAwait(false));
        } catch (ObjectDisposedException ex) {
            // Ondine is quitting, or the torrent went while the peers were read.
            Logger.Debug(ex, "The peers of torrent {Id} couldn't be read", id);
            return [];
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
        var (result, added, failed) = await AddAsync(
            link.InfoHashes,
            link.Name ?? "",
            () => _engine.AddAsync(link, folder),
            null,
            _ => source
        ).ConfigureAwait(false);

        Raise(TorrentAdded, added);
        RaiseFailed(failed);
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

        var (result, added, failed) = await AddAsync(
            torrent.InfoHashes,
            torrent.Name,
            () => _engine.AddAsync(torrent, folder),
            skippedFiles,
            id => _storage.StoreTorrentFile(id, contents!)
        ).ConfigureAwait(false);

        Raise(TorrentAdded, added);
        RaiseFailed(failed);
        return result;
    }

    public async Task PauseAsync(string id) {
        List<TorrentInfo> failed = [];
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(id) is { } entry) {
                await PauseLockedAsync(entry).ConfigureAwait(false);

                // Its slot is free: a queued torrent may start.
                failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
                SaveLocked();
            }
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
    }

    public async Task<ResumeResult> ResumeAsync(string id) {
        List<TorrentInfo> failed;
        TorrentInfo? refused;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(id) is not { } entry) {
                return ResumeResult.NotFound;
            }

            if (IsBlocked) {
                Logger.Information("Resume of torrent {Id} refused: the kill switch is blocking", id);
                return ResumeResult.BlockedByVpn;
            }

            // Resumed by hand, it goes first in its group: a queued torrent starts.
            entry.ResumedOrder = ++_resumes;
            refused = await ResumeLockedAsync(entry).ConfigureAwait(false);
            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
        } finally {
            _lock.Release();
        }

        Raise(TorrentFailed, refused);
        RaiseFailed(failed);
        return refused is null && !failed.Exists(info => info.Id == id)
            ? ResumeResult.Resumed
            : ResumeResult.NotEnoughSpace;
    }

    public async Task PauseAllAsync() {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            foreach (var entry in Entries()) {
                await PauseLockedAsync(entry).ConfigureAwait(false);
            }

            await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
        } finally {
            _lock.Release();
        }
    }

    public async Task<ResumeResult> ResumeAllAsync() {
        var failed = new List<TorrentInfo>();
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (IsBlocked) {
                Logger.Information("Resume of every torrent refused: the kill switch is blocking");
                return ResumeResult.BlockedByVpn;
            }

            // Every torrent at once moves none ahead of the others: the added order stands.
            foreach (var entry in Entries()) {
                if (await ResumeLockedAsync(entry).ConfigureAwait(false) is { } info) {
                    failed.Add(info);
                }
            }

            failed.AddRange(await ApplyPlanLockedAsync().ConfigureAwait(false));
            SaveLocked();
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
        return failed.Count == 0 ? ResumeResult.Resumed : ResumeResult.NotEnoughSpace;
    }

    /// <remarks>
    /// Once the torrent has stopped it's out of the list, whatever follows: its downloaded files are deleted here one
    /// by one, so a file another program has open stays and the others still go, and the cache entries, the
    /// <c>.torrent</c> copy, the plan and the save all happen in any case.
    /// </remarks>
    public async Task<int> RemoveAsync(string id, bool deleteFiles) {
        List<TorrentInfo> failed = [];
        var left = 0;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(id) is not { } entry) {
                return 0;
            }

            var manager = entry.Manager;
            await StopLockedAsync(entry).ConfigureAwait(false);

            // Read while the torrent is still whole: where its files are.
            List<string> files = deleteFiles && manager.HasMetadata ? FilePathsOf(manager) : [];
            Unregister(entry);

            try {
                await _engine.RemoveAsync(manager, RemoveMode.CacheDataOnly).ConfigureAwait(false);
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                // It's out of Ondine's list already; what's left of it in the engine goes when Ondine closes.
                Logger.Warning(ex, "The engine didn't remove torrent {Id} cleanly", id);
            }

            left = DeleteFiles(files, id);
            if (deleteFiles && manager.HasMetadata) {
                DeleteEmptyFolders(manager.ContainingDirectory, manager.SavePath);
            }

            // The .torrent copy and every cache entry go, whether or not the downloaded files do.
            _storage.Delete(entry.Id, manager.InfoHashes);
            Logger.Information("Removed torrent {Id}, files deleted: {DeleteFiles}, files left: {Left}", id,
                deleteFiles, left);

            // Its slot is free: a queued torrent may start.
            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
        return left;
    }

    /// <summary>Every path a torrent's files may have on disk, finished or not, each once.</summary>
    private static List<string> FilePathsOf(TorrentManager manager) => [
        .. manager.Files
            .SelectMany(static file => new[] { file.DownloadCompleteFullPath, file.DownloadIncompleteFullPath })
            .Where(static path => !String.IsNullOrEmpty(path))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Deletes each file in <paramref name="paths"/> that's there, on its own.</summary>
    /// <returns>How many are there still, because another program has them open or they can't be deleted.</returns>
    private static int DeleteFiles(IEnumerable<string> paths, string id) {
        var left = 0;

        foreach (var path in paths) {
            try {
                if (File.Exists(path)) {
                    File.Delete(path);
                }
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                Logger.Warning(ex, "Couldn't delete {Path} of the removed torrent {Id}", path, id);
                left++;
            }
        }

        return left;
    }

    public async Task ApplyOptionsAsync(EngineOptions options) {
        ArgumentNullException.ThrowIfNull(options);
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            // Built with the bind address as it is now, so a port change while protected stays on the
            // VPN's address, and while blocked there's still no listener and no DHT.
            await _engine.UpdateSettingsAsync(_builder.CreateSettings(options)).ConfigureAwait(false);
            _options = options;
            DiskSpace.Enabled = options.ReserveDiskSpace;
            // Read as each file is created, so the next file is reserved or sparse as asked now.
            _builder.PreallocateFiles = options.ReserveDiskSpace;
        } finally {
            _lock.Release();
        }
    }

    public async Task StartAsync() {
        List<TorrentInfo> failed;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed || _started) {
                return;
            }

            _started = true;

            foreach (var entry in Entries()) {
                // The kill switch starts the engine only once it may run; should it be blocking after all, the
                // torrents wait in the block set.
                entry.PausedByBlock = IsBlocked && entry.WantsToRun;
            }

            if (IsBlocked) {
                Logger.Warning("The engine was started while the kill switch is blocking; nothing starts");
            }

            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
            Logger.Information("The engine started");
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
    }

    public async Task StopForBlockAsync() {
        // First of all, before waiting for anything else to end: from here on no socket opens.
        _builder.BindAddress.SetBlocked();
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            // Built while blocked: no listener and no DHT. A failure is logged and the torrents stop all the same.
            await ApplyBlockedSettingsLockedAsync().ConfigureAwait(false);
            var stopped = 0;

            foreach (var entry in Entries()) {
                // Queued and metered torrents join the block set too, so after the block they wait for it to be
                // resumed like the torrents it stopped, instead of starting by themselves.
                if (entry.WantsToRun) {
                    entry.PausedByBlock = true;
                }

                // Every running torrent stops, whatever its holds say.
                if (!IsRunning(entry.Manager.State)) {
                    continue;
                }

                try {
                    StoppingForBlock?.Invoke(entry);
                    await StopLockedAsync(entry).ConfigureAwait(false);
                    stopped++;
                } catch (Exception ex) when (ex is not OutOfMemoryException) {
                    // One torrent that won't stop must not keep the others running.
                    Logger.Error(ex, "Torrent {Id} didn't stop for the block", entry.Id);
                }
            }

            SaveLocked();
            Logger.Information("Blocked: {Count} torrents stopped", stopped);
        } finally {
            _lock.Release();
        }
    }

    public async Task RebindAsync(IPAddress? ipv4, IPAddress? ipv6) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            try {
                if (ipv4 is null && ipv6 is not null) {
                    throw new ArgumentException("An IPv6 address can't be bound without an IPv4 one.", nameof(ipv6));
                }

                if (ipv4 is null) {
                    _builder.BindAddress.SetAny();
                } else {
                    _builder.BindAddress.SetBound(ipv4, ipv6);
                }

                await _engine.UpdateSettingsAsync(_builder.CreateSettings(_options)).ConfigureAwait(false);
                Logger.Information(
                    "Bound to {IPv4} and {IPv6}",
                    ipv4?.ToString() ?? "any address",
                    ipv6?.ToString() ?? (ipv4 is null ? "any address" : "no IPv6")
                );
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                // Fail closed: whatever went wrong, nothing opens until the next rebind succeeds.
                _builder.BindAddress.SetBlocked();
                await ApplyBlockedSettingsLockedAsync().ConfigureAwait(false);
                throw;
            }
        } finally {
            _lock.Release();
        }
    }

    public async Task ResumeAfterBlockAsync() {
        List<TorrentInfo> failed;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            if (IsBlocked || !_started) {
                Logger.Warning("The block set wasn't resumed: the engine may not run yet");
                return;
            }

            var released = 0;

            foreach (var entry in Entries().Where(entry => entry.PausedByBlock)) {
                entry.PausedByBlock = false;
                released++;
            }

            // Those that still have another hold, a metered network's say, stay stopped.
            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
            Logger.Information("Released {Count} torrents from the block set", released);
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
    }

    public async Task HoldForMeteredAsync() {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            _meteredHold = true;
            var held = 0;

            foreach (var entry in Entries().Where(entry => entry.WantsToRun && !entry.PausedByMetered)) {
                entry.PausedByMetered = true;
                held++;
            }

            await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
            Logger.Information("Metered network: {Count} torrents paused", held);
        } finally {
            _lock.Release();
        }
    }

    public async Task ReleaseMeteredAsync() {
        List<TorrentInfo> failed;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            _meteredHold = false;
            var released = 0;

            foreach (var entry in Entries().Where(entry => entry.PausedByMetered)) {
                entry.PausedByMetered = false;
                released++;
            }

            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
            Logger.Information("No metered network: {Count} torrents released", released);
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
    }

    public void SetSeedingGoal(SeedingGoal goal) {
        _seedingGoal = goal ?? throw new ArgumentNullException(nameof(goal));
        Logger.Information("Seeding goal: {Goal}", goal);
    }

    public async Task SetRunLimitsAsync(RunLimits limits) {
        ArgumentNullException.ThrowIfNull(limits);
        List<TorrentInfo> failed;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            _limits = limits;
            Logger.Information(
                "Active torrent limits: {Downloads} downloads, {Seeds} seeds",
                limits.MaximumActiveDownloads, limits.MaximumActiveSeeds
            );
            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);

            if (failed.Count > 0) {
                SaveLocked();
            }
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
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

            // Whatever the stop throws, the session's totals are saved and the engine goes.
            try {
                await _engine.StopAllAsync(StopTimeout).ConfigureAwait(false);
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                Logger.Warning(ex, "The torrents didn't stop cleanly");
            } finally {
                try {
                    SaveLocked();
                } finally {
                    _engine.Dispose();
                }
            }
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
        List<TorrentInfo> failed = [];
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
                // Their slots are free: a queued seed may start.
                failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
                SaveLocked();
            }
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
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
            RaiseFailed(await CheckArrivedMetadataAsync(entry).ConfigureAwait(false));
        }

        if (StatusMapper.IsFinish(oldState, newState)) {
            Logger.Information("Torrent {Id} finished downloading", entry.Id);
            Raise(TorrentFinished, ToInfo(entry));
        }

        if (newState == TorrentState.Error) {
            Logger.Warning(entry.Manager.Error?.Exception, "Torrent {Id} stopped with an error", entry.Id);
            Raise(TorrentFailed, ToInfo(entry));
        }

        // A finished download moves to the seeds, a check can find a torrent complete, and a torrent that failed
        // or stopped frees its slot: each changes the plan.
        if (newState is TorrentState.Seeding or TorrentState.Downloading or TorrentState.Stopped or TorrentState.Error) {
            await ReplanAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Plans again and starts and stops torrents to match; after a change the service didn't make itself.</summary>
    internal async Task ReplanAsync() {
        if (_disposed) {
            return;
        }

        List<TorrentInfo> failed;
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed) {
                return;
            }

            failed = await ApplyPlanLockedAsync().ConfigureAwait(false);

            if (failed.Count > 0) {
                SaveLocked();
            }
        } finally {
            _lock.Release();
        }

        RaiseFailed(failed);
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
    private async Task<(AddResult Result, TorrentInfo? Added, IReadOnlyList<TorrentInfo> Failed)> AddAsync(
        InfoHashes hashes,
        string name,
        Func<Task<TorrentManager>> add,
        IReadOnlySet<int>? skippedFiles,
        Func<string, TorrentSource> source
    ) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (Find(hashes) is { } existing) {
                return (AddResult.AlreadyPresent(existing.Id, existing.Manager.Name), null, []);
            }

            TorrentManager manager;

            try {
                manager = await add().ConfigureAwait(false);
            } catch (Exception ex) when (ex is TorrentException or IOException or UnauthorizedAccessException) {
                Logger.Warning(ex, "Adding torrent {Name} failed", name);
                return (AddResult.Invalid(_("Can't add {0}: {1}", name, ex.Message)), null, []);
            }

            var skipped = await SkipFilesAsync(manager, skippedFiles ?? new HashSet<int>()).ConfigureAwait(false);
            var id = IdOf(manager.InfoHashes);

            if (CheckSpace(manager) is { } shortage) {
                await _engine.RemoveAsync(manager, RemoveMode.CacheDataOnly).ConfigureAwait(false);
                Logger.Information("Refused torrent {Id}: {Reason}", id, shortage.Describe());
                return (AddResult.NotEnoughSpace(manager.Name, shortage), null, []);
            }

            TorrentSource kept;

            try {
                kept = source(id);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                Logger.Warning(ex, "Couldn't keep a copy of torrent {Id}", id);
                await _engine.RemoveAsync(manager, RemoveMode.CacheDataOnly).ConfigureAwait(false);
                return (AddResult.Invalid(_("Can't add {0}: {1}", name, ex.Message)), null, []);
            }

            var entry = Register(manager, kept, Now, skipped, new TransferTotals());

            if (IsBlocked || !_started) {
                // Nothing may start yet: it waits with the others, and starts when they do.
                entry.PausedByBlock = true;
                Logger.Information("Torrent {Id} waits for the engine to start", entry.Id);
            }

            if (_meteredHold) {
                // It waits for an unmetered network with the others, unless the user resumes it.
                entry.PausedByMetered = true;
            }

            // It starts, or waits as Queued when its group is full. It fitted a moment ago, so its own space
            // check passes.
            var failed = await ApplyPlanLockedAsync().ConfigureAwait(false);
            SaveLocked();
            Logger.Information("Added torrent {Id} to {Folder}", entry.Id, manager.SavePath);
            return (AddResult.Added(entry.Id, manager.Name), ToInfo(entry), failed);
        } finally {
            _lock.Release();
        }
    }

    /// <summary>
    /// Adds one torrent of the last session to the engine, with its holds and totals, without starting it.
    /// </summary>
    /// <returns>
    /// The torrent's entry, or null when it's already in the list, or couldn't be restored: then it's kept in
    /// <see cref="_unrestored"/>, to be written back as it was.
    /// </returns>
    private async Task<TorrentEntry?> RestoreLockedAsync(StoredTorrent stored) {
        if (Restoring is { } restoring) {
            await restoring(stored).ConfigureAwait(false);
        }

        var source = stored.Source!;
        TorrentManager manager;

        try {
            if (source.Kind == TorrentSourceKind.Magnet) {
                if (!MagnetLink.TryParse(source.Value, out var link)) {
                    Logger.Warning("Skipped stored torrent {Id}: its magnet link isn't valid", stored.Id);
                    _unrestored.Add(stored);
                    return null;
                }

                if (Find(link.InfoHashes) is not null) {
                    return null;
                }

                manager = await _engine.AddAsync(link, stored.SaveFolder).ConfigureAwait(false);
            } else {
                var (torrent, _, reason) = await LoadTorrentAsync(_storage.PathOf(source)).ConfigureAwait(false);

                if (torrent is null) {
                    // Perhaps for a moment only, as a copy another program holds open: it's kept for the next start.
                    Logger.Warning("Skipped stored torrent {Id}: {Reason}", stored.Id, reason);
                    _unrestored.Add(stored);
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
            _unrestored.Add(stored);
            return null;
        }

        try {
            return await RegisterRestoredLockedAsync(manager, stored).ConfigureAwait(false);
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            // Out of the engine again, its cache and files kept, so the next start can try it.
            try {
                await _engine.RemoveAsync(manager, RemoveMode.KeepAllData).ConfigureAwait(false);
            } catch (Exception removal) when (removal is not OutOfMemoryException) {
                Logger.Warning(removal, "Couldn't take torrent {Id} out of the engine again", stored.Id);
            }

            throw;
        }
    }

    /// <summary>Gives a restored torrent its skipped files, holds and totals, and adds it to the list.</summary>
    private async Task<TorrentEntry> RegisterRestoredLockedAsync(TorrentManager manager, StoredTorrent stored) {
        var source = stored.Source!;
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
        return entry;
    }

    /// <summary>
    /// Plans which torrents run and which wait as Queued, then stops and starts torrents to match: first the stops,
    /// so the slots are free, then the starts, each after its space check. Before <see cref="StartAsync"/> and
    /// while <see cref="BindAddress"/> is blocked, nothing starts; stopping is always allowed. Called under the
    /// lock after every change.
    /// </summary>
    /// <returns>The snapshots of the torrents that didn't fit on their drives, to raise as failed.</returns>
    private async Task<List<TorrentInfo>> ApplyPlanLockedAsync() {
        var failed = new List<TorrentInfo>();

        if (_disposed) {
            return failed;
        }

        // A torrent refused for space gets a hold and frees its slot, so the plan is made again. Each round holds
        // one more torrent, so this ends.
        while (true) {
            var entries = Entries();
            var plan = RunPlanner.Plan(entries.Select(CandidateOf), _limits);

            foreach (var entry in entries) {
                entry.IsQueued = plan.DecisionFor(entry.Id) == RunDecision.Queued;
            }

            foreach (var entry in entries) {
                if (plan.DecisionFor(entry.Id) == RunDecision.Run || !IsRunning(entry.Manager.State)) {
                    continue;
                }

                try {
                    await StopLockedAsync(entry).ConfigureAwait(false);
                    Logger.Information("Torrent {Id} stopped: {Decision}", entry.Id, plan.DecisionFor(entry.Id));
                } catch (Exception ex) when (ex is not OutOfMemoryException) {
                    Logger.Error(ex, "Torrent {Id} didn't stop as planned", entry.Id);
                }
            }

            var refused = false;

            foreach (var entry in entries) {
                // Checked before each start: a block may have begun since the last one.
                if (!_started || IsBlocked) {
                    return failed;
                }

                if (plan.DecisionFor(entry.Id) != RunDecision.Run
                    || entry.Manager.State is not (TorrentState.Stopped or TorrentState.Paused)) {
                    continue;
                }

                if (await StartCheckedLockedAsync(entry).ConfigureAwait(false) is { } info) {
                    failed.Add(info);
                    refused = true;
                }
            }

            if (!refused) {
                return failed;
            }
        }
    }

    /// <summary>One torrent as the planner sees it; <paramref name="addedOrder"/> is its place in the list.</summary>
    private static RunCandidate CandidateOf(TorrentEntry entry, int addedOrder) {
        var manager = entry.Manager;
        var (_, remaining) = Wanted(manager);

        return new RunCandidate(
            entry.Id,
            entry.Holds,
            manager.HasMetadata && remaining == 0,
            addedOrder,
            entry.ResumedOrder,
            manager.State == TorrentState.Error
        );
    }

    /// <summary>
    /// Whether a torrent in <paramref name="state"/> runs, or is getting ready to: anything but stopped or failed.
    /// </summary>
    private static bool IsRunning(TorrentState state) =>
        state is not (TorrentState.Stopped or TorrentState.Stopping or TorrentState.Paused or TorrentState.Error);

    /// <summary>
    /// Starts a stopped torrent after checking its disk space. One that doesn't fit stays stopped with the
    /// lack-of-space error; one that fails to start is logged.
    /// </summary>
    /// <returns>The torrent's snapshot when it doesn't fit on its drive, to raise as failed.</returns>
    private async Task<TorrentInfo?> StartCheckedLockedAsync(TorrentEntry entry) {
        var manager = entry.Manager;

        if (manager.State is not (TorrentState.Stopped or TorrentState.Paused)) {
            return null;
        }

        // A torrent restored from the cache is checked too, so it can't fill the drive.
        if (CheckSpace(manager) is { } shortage) {
            entry.NoSpaceError = shortage.Describe();
            Logger.Information("Torrent {Id} not started: {Reason}", entry.Id, entry.NoSpaceError);
            return ToInfo(entry);
        }

        try {
            await manager.StartAsync().ConfigureAwait(false);
        } catch (TorrentException ex) {
            Logger.Warning(ex, "Torrent {Id} didn't start", entry.Id);
        }

        return null;
    }

    /// <summary>
    /// Applies settings built while <see cref="BindAddress"/> is blocked: no listener and no DHT. A failure is
    /// only logged, since no socket can open while it's blocked anyway.
    /// </summary>
    private async Task ApplyBlockedSettingsLockedAsync() {
        try {
            await _engine.UpdateSettingsAsync(_builder.CreateSettings(_options)).ConfigureAwait(false);
        } catch (Exception ex) when (ex is not OutOfMemoryException) {
            Logger.Error(ex, "Taking the listener and DHT away failed");
        }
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

    /// <summary>
    /// Stops a torrent for the user; it stays paused until resumed. One the kill switch or a metered network
    /// stopped becomes the user's pause, so it no longer resumes with the block set or an unmetered network, and
    /// it loses its place at the front of the queue.
    /// </summary>
    private async Task PauseLockedAsync(TorrentEntry entry) {
        entry.PausedByBlock = false;
        entry.PausedByMetered = false;
        entry.UserPaused = true;
        entry.ResumedOrder = null;
        await StopLockedAsync(entry).ConfigureAwait(false);
    }

    /// <summary>
    /// Clears the holds of a torrent the user resumes, checking its disk space again first; called only while
    /// the kill switch isn't blocking. One the kill switch stopped leaves the block set, and one a metered network
    /// paused is let go until the network changes again. A torrent past its seeding goal seeds on: the goal
    /// doesn't stop it again. The plan then starts it, or queues it. Before the engine's first start, it waits to
    /// start with the others.
    /// </summary>
    /// <returns>The torrent's snapshot when it was refused for lack of space, to raise as failed.</returns>
    private async Task<TorrentInfo?> ResumeLockedAsync(TorrentEntry entry) {
        var manager = entry.Manager;
        var now = Now;
        entry.Fold(now);
        entry.UserPaused = false;
        entry.PausedByMetered = false;

        if (!_started) {
            // The first start checks its space again and starts it.
            entry.NoSpaceError = null;
            entry.PausedByBlock = true;
            return null;
        }

        entry.PausedByBlock = false;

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
            // Stopping clears MonoTorrent's error, so the plan starts the torrent afresh.
            await StopLockedAsync(entry).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>
    /// Checks a magnet link whose details just arrived, and stops it with the lack-of-space error when it
    /// doesn't fit.
    /// </summary>
    /// <returns>The snapshots of the torrents that didn't fit, this one first, to raise as failed.</returns>
    private async Task<List<TorrentInfo>> CheckArrivedMetadataAsync(TorrentEntry entry) {
        await _lock.WaitAsync().ConfigureAwait(false);

        try {
            if (_disposed || Find(entry.Id) != entry || CheckSpace(entry.Manager) is not { } shortage) {
                return [];
            }

            entry.NoSpaceError = shortage.Describe();
            Logger.Information("Stopped torrent {Id}: {Reason}", entry.Id, entry.NoSpaceError);
            await StopLockedAsync(entry).ConfigureAwait(false);
            List<TorrentInfo> failed = [ToInfo(entry), .. await ApplyPlanLockedAsync().ConfigureAwait(false)];
            SaveLocked();
            return failed;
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
    /// <para>
    /// MonoTorrent writes a torrent's fast-resume file without waiting each time the torrent starts downloading or
    /// seeding, and again at the end of a stop. A stop right after a start can find that first write still going,
    /// and its own write then fails with an <see cref="IOException"/> although the torrent has stopped. The stop
    /// stands: the file on disk was written a moment ago, and at worst the next start checks the data again.
    /// </para>
    /// <para>
    /// A start that is still finishing (writing its fast-resume data after the check) sets the torrent's next mode
    /// without looking whether a stop came in meanwhile, so it can undo the stop: the torrent runs on, and the
    /// stop fails with an <see cref="ObjectDisposedException"/>. The two can also meet: the start writes its
    /// fast-resume data while the stop writes its own, and runs the torrent again once that write is done, so the
    /// stop's write fails with an <see cref="IOException"/> and the torrent isn't stopped. Either way, the stop
    /// waits a moment for that start to settle and is then made again. Should such a start undo a stop that did
    /// finish, the state change it causes plans again, and the plan stops the torrent once more, since it has a
    /// hold or no slot.
    /// </para>
    /// </remarks>
    private async Task StopLockedAsync(TorrentEntry entry) {
        var manager = entry.Manager;

        for (var attempt = 1; ; attempt++) {
            if (manager.State is TorrentState.Stopped or TorrentState.Stopping) {
                return;
            }

            entry.Fold(Now);

            try {
                await StopManager(manager, StopTimeout).ConfigureAwait(false);
                return;
            } catch (IOException ex) when (manager.State == TorrentState.Stopped) {
                Logger.Warning(ex, "Torrent {Id} stopped, but its fast-resume data wasn't written", entry.Id);
                return;
            } catch (Exception ex) when ((ex is IOException or ObjectDisposedException) && attempt < StopAttempts) {
                Logger.Warning(ex, "Torrent {Id} was started again while it stopped; stopping it again", entry.Id);
            }

            await Task.Delay(StopRetryDelay).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the list with every torrent's totals folded up to now. Called under the lock.</summary>
    private void SaveLocked() {
        var now = Now;

        // The torrents that couldn't be restored this session come after the others, as they were.
        _storage.Save([.. Entries().Select(entry => entry.ToStored(now)), .. _unrestored]);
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

        // Added again by hand, it's in the list; the copy that couldn't be restored goes.
        _unrestored.RemoveAll(stored => String.Equals(stored.Id, entry.Id, StringComparison.OrdinalIgnoreCase));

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
        } catch (ObjectDisposedException) when (_disposed) {
            // A change that arrived while Ondine was closing; the exit path stopped and saved everything.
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

    /// <summary>Raises <see cref="TorrentFailed"/> for each torrent that didn't fit on its drive.</summary>
    private void RaiseFailed(IEnumerable<TorrentInfo> failed) {
        foreach (var info in failed) {
            Raise(TorrentFailed, info);
        }
    }

    private TorrentInfo ToInfo(TorrentEntry entry) {
        var manager = entry.Manager;
        var (size, remaining) = Wanted(manager);
        var complete = manager.HasMetadata && remaining == 0;
        var status = StatusMapper.Map(manager.State, entry.Holds, entry.IsQueued);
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
    internal static (long Size, long Remaining) Wanted(TorrentManager manager) {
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
