using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Services;

/// <summary>An <see cref="IMeteredControl"/> that only records what it was asked, in order.</summary>
internal sealed class RecordingMeteredControl: IMeteredControl {
    private readonly Lock _lock = new();
    private readonly List<string> _calls = [];

    /// <summary>Thrown by every hold and release while set, after it's recorded.</summary>
    public Exception? Failure { get; set; }

    /// <summary>What was asked, in order: "Hold" or "Release".</summary>
    public IReadOnlyList<string> Calls {
        get {
            lock (_lock) {
                return [.. _calls];
            }
        }
    }

    public Task HoldForMeteredAsync() => Record("Hold");

    public Task ReleaseMeteredAsync() => Record("Release");

    public void Clear() {
        lock (_lock) {
            _calls.Clear();
        }
    }

    private Task Record(string call) {
        lock (_lock) {
            _calls.Add(call);
        }

        return Failure is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }
}
