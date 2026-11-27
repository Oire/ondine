using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// An <see cref="IMeteredState"/> whose state a test sets, raising the event from the caller's thread.
/// </summary>
internal sealed class FakeMeteredState: IMeteredState {
    private readonly Lock _lock = new();
    private EventHandler? _changed;

    public event EventHandler? Changed {
        add { lock (_lock) { _changed += value; } }
        remove { lock (_lock) { _changed -= value; } }
    }

    public bool IsMetered { get; private set; }

    public int HandlerCount {
        get {
            lock (_lock) {
                return _changed?.GetInvocationList().Length ?? 0;
            }
        }
    }

    /// <summary>Changes the state and raises <see cref="Changed"/>.</summary>
    public void Change(bool isMetered) {
        IsMetered = isMetered;
        EventHandler? handler;
        lock (_lock) {
            handler = _changed;
        }

        handler?.Invoke(this, EventArgs.Empty);
    }
}
