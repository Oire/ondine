using Oire.Ondine.Engine;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// An <see cref="ITorrentService"/> for interface tests: it hands out the snapshot a test sets, and raises its
/// events when the test says, from whatever thread the test calls from. It never touches an engine. Adds are
/// recorded; unless the test says otherwise, each one is added and joins the snapshot.
/// </summary>
internal sealed class FakeTorrentService: ITorrentService {
    private readonly Lock _lock = new();
    private IReadOnlyList<TorrentInfo> _snapshot = [];
    private EventHandler<TorrentInfo>? _added;
    private EventHandler<TorrentInfo>? _finished;
    private EventHandler<TorrentInfo>? _failed;
    private readonly List<AddCall> _addCalls = [];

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

    /// <summary>The paths of the torrent files read, in order.</summary>
    public List<string> FilesRead { get; } = [];

    public void RaiseAdded(TorrentInfo torrent) => Handler(() => _added)?.Invoke(this, torrent);

    public void RaiseFinished(TorrentInfo torrent) => Handler(() => _finished)?.Invoke(this, torrent);

    public void RaiseFailed(TorrentInfo torrent) => Handler(() => _failed)?.Invoke(this, torrent);

    public IReadOnlyList<TorrentInfo> GetSnapshot() => Snapshot;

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

    public Task PauseAsync(string id) => Task.CompletedTask;

    public Task<ResumeResult> ResumeAsync(string id) => Task.FromResult(ResumeResult.Resumed);

    public Task RemoveAsync(string id, bool deleteFiles) => Task.CompletedTask;

    public Task PauseAllAsync() => Task.CompletedTask;

    public Task<ResumeResult> ResumeAllAsync() => Task.FromResult(ResumeResult.Resumed);

    public Task ApplyOptionsAsync(EngineOptions options) => Task.CompletedTask;

    public void SetSeedingGoal(SeedingGoal goal) {
    }

    public Task SetRunLimitsAsync(RunLimits limits) => Task.CompletedTask;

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

    private static int Count(Delegate? handler) => handler?.GetInvocationList().Length ?? 0;

    private EventHandler<TorrentInfo>? Handler(Func<EventHandler<TorrentInfo>?> read) {
        lock (_lock) {
            return read();
        }
    }
}
