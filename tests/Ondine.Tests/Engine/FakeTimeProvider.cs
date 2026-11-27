namespace Oire.Ondine.Tests.Engine;

/// <summary>A clock that stands still until a test moves it. Timers it creates still run on real time.</summary>
internal sealed class FakeTimeProvider: TimeProvider {
    private readonly Lock _lock = new();
    private DateTimeOffset _now = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() {
        lock (_lock) {
            return _now;
        }
    }

    /// <summary>Moves the clock on by <paramref name="by"/>.</summary>
    public void Advance(TimeSpan by) {
        lock (_lock) {
            _now += by;
        }
    }
}
