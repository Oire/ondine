using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// An <see cref="IMeteredState"/> whose state a test sets, raising the event from the caller's thread. As an
/// <see cref="IMeteredWatch"/>, it records the "Pause on metered networks" values Settings puts in force.
/// </summary>
internal sealed class FakeMeteredState: IMeteredState, IMeteredWatch {
    private readonly Lock _lock = new();
    private EventHandler? _changed;

    /// <summary>Every value of "Pause on metered networks" put in force, in order.</summary>
    public List<bool> Configured { get; } = [];

    /// <summary>Thrown by every configuration while set, after it's recorded.</summary>
    public Exception? ConfigureFailure { get; set; }

    public Task ConfigureAsync(bool pauseOnMetered) {
        Configured.Add(pauseOnMetered);
        return ConfigureFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }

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
