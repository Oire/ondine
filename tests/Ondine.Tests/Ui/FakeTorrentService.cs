using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// An <see cref="ITorrentService"/> for interface tests: it hands out the snapshot a test sets, and raises its
/// events when the test says, from whatever thread the test calls from. It never touches an engine.
/// </summary>
internal sealed class FakeTorrentService: ITorrentService {
    private readonly Lock _lock = new();
    private IReadOnlyList<TorrentInfo> _snapshot = [];
    private EventHandler<TorrentInfo>? _added;
    private EventHandler<TorrentInfo>? _finished;
    private EventHandler<TorrentInfo>? _failed;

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

    public void RaiseAdded(TorrentInfo torrent) => Handler(() => _added)?.Invoke(this, torrent);

    public void RaiseFinished(TorrentInfo torrent) => Handler(() => _finished)?.Invoke(this, torrent);

    public void RaiseFailed(TorrentInfo torrent) => Handler(() => _failed)?.Invoke(this, torrent);

    public IReadOnlyList<TorrentInfo> GetSnapshot() => Snapshot;

    public Task<TorrentFileInfo> ReadTorrentFileAsync(string path) => throw new NotSupportedException();

    public Task<AddResult> AddMagnetAsync(string uri, string folder) => throw new NotSupportedException();

    public Task<AddResult> AddTorrentFileAsync(string path, string folder, IReadOnlySet<int>? skippedFiles = null) =>
        throw new NotSupportedException();

    public Task PauseAsync(string id) => Task.CompletedTask;

    public Task<ResumeResult> ResumeAsync(string id) => Task.FromResult(ResumeResult.Resumed);

    public Task RemoveAsync(string id, bool deleteFiles) => Task.CompletedTask;

    public Task PauseAllAsync() => Task.CompletedTask;

    public Task<ResumeResult> ResumeAllAsync() => Task.FromResult(ResumeResult.Resumed);

    public Task ApplyOptionsAsync(EngineOptions options) => Task.CompletedTask;

    public void SetSeedingGoal(SeedingGoal goal) {
    }

    public Task SetRunLimitsAsync(RunLimits limits) => Task.CompletedTask;

    private static int Count(Delegate? handler) => handler?.GetInvocationList().Length ?? 0;

    private EventHandler<TorrentInfo>? Handler(Func<EventHandler<TorrentInfo>?> read) {
        lock (_lock) {
            return read();
        }
    }
}
