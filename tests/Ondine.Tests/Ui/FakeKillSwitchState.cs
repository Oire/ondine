using Oire.Ondine.KillSwitch;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// An <see cref="IKillSwitchState"/> whose state a test sets, raising the event from the caller's thread. As an
/// <see cref="IKillSwitchControl"/>, it records the options Settings puts in force.
/// </summary>
internal sealed class FakeKillSwitchState: IKillSwitchState, IKillSwitchControl {
    private readonly Lock _lock = new();
    private EventHandler? _changed;

    /// <summary>Every set of options put in force, in order.</summary>
    public List<KillSwitchOptions> Configured { get; } = [];

    /// <summary>Thrown by every configuration while set, after it's recorded.</summary>
    public Exception? ConfigureFailure { get; set; }

    public Task ConfigureAsync(KillSwitchOptions options) {
        Configured.Add(options);
        return ConfigureFailure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }

    public event EventHandler? StateChanged {
        add { lock (_lock) { _changed += value; } }
        remove { lock (_lock) { _changed -= value; } }
    }

    public KillSwitchState State { get; private set; } = KillSwitchState.Off;

    public string? Reason { get; private set; }

    public int HandlerCount {
        get {
            lock (_lock) {
                return _changed?.GetInvocationList().Length ?? 0;
            }
        }
    }

    /// <summary>Changes the state and raises <see cref="StateChanged"/>.</summary>
    public void Change(KillSwitchState state, string? reason = null) {
        State = state;
        Reason = reason;
        EventHandler? handler;
        lock (_lock) {
            handler = _changed;
        }

        handler?.Invoke(this, EventArgs.Empty);
    }
}
