using MonoTorrent.Client;

namespace Oire.Ondine.Engine;

/// <summary>
/// One torrent <see cref="TorrentService"/> keeps: MonoTorrent's manager and Ondine's own state for it, which
/// <c>torrents.json</c> keeps between sessions. The flags change only under the service's lock; snapshots read
/// them from any thread.
/// </summary>
internal sealed class TorrentEntry {
    private volatile bool _userPaused;
    private volatile bool _pausedByBlock;
    private volatile bool _pausedByMetered;
    private volatile bool _resumedPastGoal;
    private volatile string? _noSpaceError;

    /// <param name="id">The info hash in lower-case hexadecimal.</param>
    /// <param name="manager">MonoTorrent's manager of the torrent.</param>
    /// <param name="source">Where the torrent comes from, to add it again in the next session.</param>
    /// <param name="added">When the torrent was first added.</param>
    /// <param name="skippedFiles">The indexes of the files that aren't downloaded.</param>
    /// <param name="totals">The totals of earlier sessions.</param>
    public TorrentEntry(
        string id,
        TorrentManager manager,
        TorrentSource source,
        DateTimeOffset added,
        IReadOnlyList<int> skippedFiles,
        TransferTotals totals
    ) {
        Id = id;
        Manager = manager;
        Source = source;
        Added = added;
        SkippedFiles = skippedFiles;
        Totals = totals;
    }

    /// <summary>The info hash in lower-case hexadecimal.</summary>
    public string Id { get; }

    public TorrentManager Manager { get; }

    /// <summary>Where the torrent comes from.</summary>
    public TorrentSource Source { get; }

    /// <summary>When the torrent was added.</summary>
    public DateTimeOffset Added { get; }

    /// <summary>The indexes of the files that aren't downloaded.</summary>
    public IReadOnlyList<int> SkippedFiles { get; }

    /// <summary>The bytes and seeding time over every session.</summary>
    public TransferTotals Totals { get; }

    /// <summary>Whether the user paused it, or its seeding goal stopped it.</summary>
    public bool UserPaused {
        get => _userPaused;
        set => _userPaused = value;
    }

    /// <summary>Whether the kill switch stopped it. Kept between sessions; the kill switch sets it.</summary>
    public bool PausedByBlock {
        get => _pausedByBlock;
        set => _pausedByBlock = value;
    }

    /// <summary>Whether it was paused for a metered network. Kept between sessions; metered networks set it.</summary>
    public bool PausedByMetered {
        get => _pausedByMetered;
        set => _pausedByMetered = value;
    }

    /// <summary>Whether the user resumed it after it reached its seeding goal, so the goal doesn't stop it again.</summary>
    public bool ResumedPastGoal {
        get => _resumedPastGoal;
        set => _resumedPastGoal = value;
    }

    /// <summary>
    /// The text of Ondine's lack-of-space stop, or null. MonoTorrent can't be put into its own Error state
    /// from outside, so this is Ondine's own hold.
    /// </summary>
    public string? NoSpaceError {
        get => _noSpaceError;
        set => _noSpaceError = value;
    }

    /// <summary>Whether Ondine means it to run: neither paused by the user nor held for space or by an error.</summary>
    public bool WantsToRun => !UserPaused && NoSpaceError is null && Manager.State != TorrentState.Error;

    /// <summary>Whether anything keeps it from starting: the user, the kill switch, a metered network or a lack of space.</summary>
    public bool IsHeld => UserPaused || PausedByBlock || PausedByMetered || NoSpaceError is not null;

    /// <summary>Adds what this run of the torrent sent, received and seeded since the last fold to <see cref="Totals"/>.</summary>
    public void Fold(DateTimeOffset now) => Totals.Fold(
        Manager.Monitor.DataBytesSent,
        Manager.Monitor.DataBytesReceived,
        Manager.State == TorrentState.Seeding,
        now
    );

    /// <summary>The totals up to <paramref name="now"/>, without folding.</summary>
    public (long Uploaded, long Downloaded, TimeSpan SeedingTime) CurrentTotals(DateTimeOffset now) =>
        Totals.Peek(Manager.Monitor.DataBytesSent, Manager.Monitor.DataBytesReceived, now);

    /// <summary>The entry as <c>torrents.json</c> keeps it, with the totals folded up to <paramref name="now"/>.</summary>
    public StoredTorrent ToStored(DateTimeOffset now) {
        Fold(now);
        var (uploaded, downloaded, seedingTime) = Totals.Peek(
            Manager.Monitor.DataBytesSent,
            Manager.Monitor.DataBytesReceived,
            now
        );

        return new StoredTorrent {
            Id = Id,
            Source = Source,
            SaveFolder = Manager.SavePath,
            SkippedFiles = SkippedFiles,
            UserPaused = UserPaused,
            PausedByBlock = PausedByBlock,
            PausedByMetered = PausedByMetered,
            NoSpaceError = NoSpaceError,
            ResumedPastGoal = ResumedPastGoal,
            Added = Added.UtcDateTime,
            UploadedBytes = uploaded,
            DownloadedBytes = downloaded,
            SeedingSeconds = (long)seedingTime.TotalSeconds,
        };
    }
}
