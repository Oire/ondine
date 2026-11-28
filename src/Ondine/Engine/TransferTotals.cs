namespace Oire.Ondine.Engine;

/// <summary>
/// One torrent's cumulative totals over every session: the bytes uploaded and downloaded, and the time spent
/// seeding. Safe to use from any thread.
/// </summary>
/// <remarks>
/// MonoTorrent counts bytes for the current run only, and sets its counters back to zero whenever a torrent
/// stops. So each <see cref="Fold"/> adds what the counters grew by since the last one; counters lower than
/// last time were reset, so all of their value is new.
/// </remarks>
internal sealed class TransferTotals {
    private readonly Lock _lock = new();
    private long _uploaded;
    private long _downloaded;
    private TimeSpan _seedingTime;
    private long _sentSeen;
    private long _receivedSeen;
    private DateTimeOffset? _seedingSince;

    /// <param name="uploaded">The bytes uploaded in earlier sessions.</param>
    /// <param name="downloaded">The bytes downloaded in earlier sessions.</param>
    /// <param name="seedingTime">The time spent seeding in earlier sessions.</param>
    public TransferTotals(long uploaded = 0, long downloaded = 0, TimeSpan seedingTime = default) {
        _uploaded = Math.Max(uploaded, 0);
        _downloaded = Math.Max(downloaded, 0);
        _seedingTime = seedingTime > TimeSpan.Zero ? seedingTime : TimeSpan.Zero;
    }

    /// <summary>
    /// Adds what this run's counters grew by since the last call, and the time spent seeding since then.
    /// </summary>
    /// <param name="sent">MonoTorrent's count of bytes sent in this run.</param>
    /// <param name="received">MonoTorrent's count of bytes received in this run.</param>
    /// <param name="seeding">Whether the torrent is seeding now.</param>
    /// <param name="now">The time now.</param>
    public void Fold(long sent, long received, bool seeding, DateTimeOffset now) {
        lock (_lock) {
            _uploaded += Growth(sent, _sentSeen);
            _downloaded += Growth(received, _receivedSeen);
            _sentSeen = sent;
            _receivedSeen = received;
            _seedingTime += SeedingSinceLastFold(now);
            _seedingSince = seeding ? now : null;
        }
    }

    /// <summary>The totals as a <see cref="Fold"/> now would leave them, without changing anything.</summary>
    public (long Uploaded, long Downloaded, TimeSpan SeedingTime) Peek(long sent, long received, DateTimeOffset now) {
        lock (_lock) {
            return (
                _uploaded + Growth(sent, _sentSeen),
                _downloaded + Growth(received, _receivedSeen),
                _seedingTime + SeedingSinceLastFold(now)
            );
        }
    }

    private static long Growth(long current, long seen) => current >= seen ? current - seen : Math.Max(current, 0);

    private TimeSpan SeedingSinceLastFold(DateTimeOffset now) =>
        _seedingSince is { } since && now > since ? now - since : TimeSpan.Zero;
}
