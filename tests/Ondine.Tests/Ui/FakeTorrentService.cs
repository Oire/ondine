using Oire.Ondine.Engine;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// An <see cref="ITorrentService"/> for interface tests: it hands out the snapshot a test sets, and raises its
/// events when the test says, from whatever thread the test calls from. It never touches an engine. Adds are
/// recorded; unless the test says otherwise, each one is added and joins the snapshot. Pauses, resumes and removals
/// are recorded too, and change the snapshot as the engine would.
/// </summary>
internal sealed class FakeTorrentService: ITorrentService {
    private readonly Lock _lock = new();
    private IReadOnlyList<TorrentInfo> _snapshot = [];
    private EventHandler<TorrentInfo>? _added;
    private EventHandler<TorrentInfo>? _finished;
    private EventHandler<TorrentInfo>? _failed;
    private readonly List<AddCall> _addCalls = [];
    private readonly List<string> _actions = [];

    public event EventHandler<TorrentInfo>? TorrentAdded {
        add { lock (_lock) { _added += value; } }
        remove { lock (_lock) { _added -= value; } }
    }

    public event EventHandler<TorrentInfo>? TorrentFinished {
        add { lock (_lock) { _finished += value; } }
        remove { lock (_lock) { _finished -= value; } }
    }

    public event EventHandler<TorrentInfo>? TorrentFailed {
        add { lock (_lock) { _failed += value; } }
        remove { lock (_lock) { _failed -= value; } }
    }

    /// <summary>How many handlers the three events have between them.</summary>
    public int HandlerCount {
        get {
            lock (_lock) {
                return Count(_added) + Count(_finished) + Count(_failed);
            }
        }
    }

    /// <summary>The torrents <see cref="GetSnapshot"/> returns, in the order they were added.</summary>
    public IReadOnlyList<TorrentInfo> Snapshot {
        get {
            lock (_lock) {
                return _snapshot;
            }
        }
        set {
            lock (_lock) {
                _snapshot = value;
            }
        }
    }

    /// <summary>Decides what an add returns; null adds the torrent, named after the link or the file.</summary>
    public Func<AddCall, AddResult>? OnAdd { get; set; }

    /// <summary>What reading a torrent file returns; null gives a valid file with two files in it.</summary>
    public Func<string, TorrentFileInfo>? OnReadTorrentFile { get; set; }

    /// <summary>Every add asked for, in order.</summary>
    public IReadOnlyList<AddCall> AddCalls {
        get {
            lock (_lock) {
                return [.. _addCalls];
            }
        }
    }

    /// <summary>
    /// Every pause, resume and removal asked for, in order: "pause a", "resume a", "remove a", "remove a with
    /// files", "pause all", "resume all".
    /// </summary>
    public IReadOnlyList<string> Actions {
        get {
            lock (_lock) {
                return [.. _actions];
            }
        }
    }

    /// <summary>What resuming a torrent returns; null resumes it.</summary>
    public Func<string, ResumeResult>? OnResume { get; set; }

    /// <summary>What Resume all returns; null resumes them all.</summary>
    public Func<ResumeResult>? OnResumeAll { get; set; }

    /// <summary>Runs before a pause, resume or removal of a torrent, with its Id, and may throw to make it fail.</summary>
    public Action<string>? BeforeAction { get; set; }

    /// <summary>
    /// What reading a torrent's details returns; null gives details named after the torrent in the snapshot, or
    /// null when the snapshot has no such torrent.
    /// </summary>
    public Func<string, TorrentDetails?>? OnGetDetails { get; set; }

    /// <summary>What reading a torrent's peers returns; null gives <see cref="PeerList"/>.</summary>
    public Func<string, IReadOnlyList<PeerDetails>>? OnGetPeers { get; set; }

    /// <summary>The peers every torrent has, unless <see cref="OnGetPeers"/> says otherwise.</summary>
    public IReadOnlyList<PeerDetails> PeerList { get; set; } = [];

    /// <summary>The Ids whose peers were read, in order.</summary>
    public List<string> PeerReads { get; } = [];

    /// <summary>The paths of the torrent files read, in order.</summary>
    public List<string> FilesRead { get; } = [];

    public void RaiseAdded(TorrentInfo torrent) => Handler(() => _added)?.Invoke(this, torrent);

    public void RaiseFinished(TorrentInfo torrent) => Handler(() => _finished)?.Invoke(this, torrent);

    public void RaiseFailed(TorrentInfo torrent) => Handler(() => _failed)?.Invoke(this, torrent);

    public IReadOnlyList<TorrentInfo> GetSnapshot() => Snapshot;

    public Task<TorrentDetails?> GetDetailsAsync(string id) {
        if (OnGetDetails is { } read) {
            return Task.FromResult(read(id));
        }

        var torrent = Snapshot.FirstOrDefault(torrent => torrent.Id == id);
        return Task.FromResult(torrent is null ? null : new TorrentDetails {
            Id = torrent.Id,
            Name = torrent.Name,
            SavePath = torrent.SavePath,
            Size = torrent.Size,
            InfoHash = torrent.Id,
            HasMetadata = true,
        });
    }

    public Task<IReadOnlyList<PeerDetails>> GetPeersAsync(string id) {
        lock (_lock) {
            PeerReads.Add(id);
        }

        return Task.FromResult(OnGetPeers?.Invoke(id) ?? PeerList);
    }

    public Task<TorrentFileInfo> ReadTorrentFileAsync(string path) {
        lock (_lock) {
            FilesRead.Add(path);
        }

        return Task.FromResult(OnReadTorrentFile?.Invoke(path) ?? new TorrentFileInfo {
            Name = Path.GetFileNameWithoutExtension(path),
            InfoHash = "0123456789abcdef0123456789abcdef01234567",
            Files = [new TorrentFileEntry(0, @"Folder\one.bin", 1024), new TorrentFileEntry(1, @"Folder\two.bin", 2048)],
        });
    }

    public Task<AddResult> AddMagnetAsync(string uri, string folder) =>
        Add(new AddCall(AddRequestKind.Magnet, uri, folder, null));

    public Task<AddResult> AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null) =>
        Add(new AddCall(AddRequestKind.TorrentFile, path, folder, skippedFiles));

    public Task PauseAsync(string id) {
        Record("pause " + id, id);
        SetStatus(id, TorrentStatus.Paused);
        return Task.CompletedTask;
    }

    public Task<ResumeResult> ResumeAsync(string id) {
        Record("resume " + id, id);
        var result = OnResume?.Invoke(id) ?? ResumeResult.Resumed;
        SetStatus(id, result switch {
            ResumeResult.Resumed => TorrentStatus.Downloading,
            ResumeResult.NotEnoughSpace => TorrentStatus.Error,
            _ => null,
        });
        return Task.FromResult(result);
    }

    /// <summary>How many files each removal with its files says it couldn't delete.</summary>
    public int FilesLeftOnRemove { get; set; }

    public Task<int> RemoveAsync(string id, bool deleteFiles) {
        Record(deleteFiles ? $"remove {id} with files" : $"remove {id}", id);
        lock (_lock) {
            _snapshot = [.. _snapshot.Where(torrent => torrent.Id != id)];
        }

        return Task.FromResult(deleteFiles ? FilesLeftOnRemove : 0);
    }

    public Task PauseAllAsync() {
        Record("pause all", null);
        foreach (var torrent in Snapshot) {
            SetStatus(torrent.Id, TorrentStatus.Paused);
        }

        return Task.CompletedTask;
    }

    public Task<ResumeResult> ResumeAllAsync() {
        Record("resume all", null);
        return Task.FromResult(OnResumeAll?.Invoke() ?? ResumeResult.Resumed);
    }

    /// <summary>Every set of engine options applied, in order.</summary>
    public List<EngineOptions> OptionsApplied { get; } = [];

    /// <summary>Every seeding goal set, in order.</summary>
    public List<SeedingGoal> GoalsSet { get; } = [];

    /// <summary>Every set of active-torrent limits set, in order.</summary>
    public List<RunLimits> LimitsSet { get; } = [];

    /// <summary>Thrown by <see cref="ApplyOptionsAsync"/>, when a test sets it.</summary>
    public Exception? ApplyOptionsFailure { get; set; }

    public Task ApplyOptionsAsync(EngineOptions options) {
        OptionsApplied.Add(options);
        return ApplyOptionsFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }

    public void SetSeedingGoal(SeedingGoal goal) => GoalsSet.Add(goal);

    /// <summary>Thrown by every change of the limits while set, after it's recorded.</summary>
    public Exception? RunLimitsFailure { get; set; }

    public Task SetRunLimitsAsync(RunLimits limits) {
        LimitsSet.Add(limits);
        return RunLimitsFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }

    private Task<AddResult> Add(AddCall call) {
        int number;
        lock (_lock) {
            _addCalls.Add(call);
            number = _addCalls.Count;
        }

        var name = call.Kind == AddRequestKind.Magnet
            ? InputParser.MagnetName(call.Value) ?? "Magnet"
            : Path.GetFileNameWithoutExtension(call.Value);
        var result = OnAdd?.Invoke(call) ?? AddResult.Added($"added-{number}", name);

        if (result.Outcome == AddOutcome.Added && result.Id is { } id) {
            Snapshot = [.. Snapshot, Torrents.Make(id, name: result.Name)];
        }

        return Task.FromResult(result);
    }

    private void Record(string action, string? id) {
        lock (_lock) {
            _actions.Add(action);
        }

        if (id is not null) {
            BeforeAction?.Invoke(id);
        }
    }

    private void SetStatus(string id, TorrentStatus? status) {
        if (status is not { } changed) {
            return;
        }

        lock (_lock) {
            _snapshot = [.. _snapshot.Select(torrent => torrent.Id == id ? torrent with { Status = changed } : torrent)];
        }
    }

    private static int Count(Delegate? handler) => handler?.GetInvocationList().Length ?? 0;

    private EventHandler<TorrentInfo>? Handler(Func<EventHandler<TorrentInfo>?> read) {
        lock (_lock) {
            return read();
        }
    }
}
