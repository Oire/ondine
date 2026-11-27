using System.Collections.Concurrent;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// One thread with a synchronization context of its own, standing in for MonoTorrent's disk thread: its
/// <see cref="MonoTorrent.PieceWriter.DiskWriter"/> must be called with a context, and MonoTorrent calls it from
/// one thread.
/// </summary>
internal sealed class DiskThread: SynchronizationContext, IDisposable {
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
    private readonly Thread _thread;

    public DiskThread() {
        _thread = new Thread(Run) { IsBackground = true, Name = "disk thread" };
        _thread.Start();
    }

    /// <summary>Runs <paramref name="work"/> on the thread; its awaits come back to it.</summary>
    public Task RunAsync(Func<Task> work) {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Post(async _ => {
            try {
                await work();
                done.SetResult();
            } catch (Exception ex) {
                done.SetException(ex);
            }
        }, null);

        return done.Task;
    }

    public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public void Dispose() {
        _queue.CompleteAdding();
        _thread.Join();
        _queue.Dispose();
    }

    private void Run() {
        SetSynchronizationContext(this);

        foreach (var (callback, state) in _queue.GetConsumingEnumerable()) {
            callback(state);
        }
    }
}
