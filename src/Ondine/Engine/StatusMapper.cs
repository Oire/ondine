using MonoTorrent.Client;
using static Oire.Ondine.Engine.EngineText;

namespace Oire.Ondine.Engine;

/// <summary>
/// Turns MonoTorrent's view of a torrent into the words and numbers the list shows: the status, the error
/// text, the time left and the ratio. Pure logic, so every <see cref="TorrentState"/> can be tested.
/// </summary>
internal static class StatusMapper {
    /// <summary>The HRESULT of ERROR_DISK_FULL.</summary>
    private const int DiskFullHResult = unchecked((int)0x80070070);

    /// <summary>The HRESULT of ERROR_HANDLE_DISK_FULL.</summary>
    private const int HandleDiskFullHResult = unchecked((int)0x80070027);

    /// <summary>The status for MonoTorrent's <paramref name="state"/>, Ondine's own holds and the plan.</summary>
    /// <param name="state">The torrent manager's state.</param>
    /// <param name="holds">
    /// What keeps the torrent from running. The holds apply only while it's stopped, in this order: no space (an
    /// Error), the kill switch (Blocked by VPN), a metered network (Paused (metered network)), the user (Paused).
    /// </param>
    /// <param name="queued">
    /// Whether the planner queued it. It applies only while the torrent is stopped and nothing holds it.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">A state this version doesn't know.</exception>
    public static TorrentStatus Map(
        TorrentState state,
        TorrentHolds holds,
        bool queued = false
    ) => state switch {
        TorrentState.Metadata or TorrentState.FetchingHashes => TorrentStatus.FetchingDetails,
        TorrentState.Hashing or TorrentState.HashingPaused => TorrentStatus.Checking,
        TorrentState.Starting or TorrentState.Downloading => TorrentStatus.Downloading,
        TorrentState.Seeding => TorrentStatus.Seeding,
        TorrentState.Stopped or TorrentState.Stopping or TorrentState.Paused => Stopped(holds, queued),
        TorrentState.Error => TorrentStatus.Error,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "A torrent state Ondine doesn't know."),
    };

    /// <summary>
    /// The error text to show with <paramref name="status"/>: the lack-of-space text, or MonoTorrent's
    /// error in plain words, or null when the torrent has no error.
    /// </summary>
    public static string? ErrorText(TorrentStatus status, Error? error, string? noSpaceError) {
        if (status != TorrentStatus.Error) {
            return null;
        }

        if (noSpaceError is not null) {
            return noSpaceError;
        }

        return error is null ? _("Unknown error") : Describe(error.Reason, error.Exception);
    }

    /// <summary>
    /// A read or write failure in plain words. A full disk and a missing folder are recognized from the
    /// exception, wherever it sits in the chain of inner exceptions.
    /// </summary>
    public static string Describe(Reason reason, Exception exception) {
        ArgumentNullException.ThrowIfNull(exception);

        for (var current = exception; current is not null; current = current.InnerException) {
            if (current.HResult is DiskFullHResult or HandleDiskFullHResult) {
                return _("Disk full");
            }

            if (current is DirectoryNotFoundException or DriveNotFoundException) {
                return _("Folder not found");
            }
        }

        var innermost = exception.GetBaseException();
        return reason == Reason.ReadFailure
            ? _("Can't read the files: {0}", innermost.Message)
            : _("Can't write the files: {0}", innermost.Message);
    }

    /// <summary>
    /// The time left: the remaining bytes divided by the download rate. Zero when nothing remains, and
    /// null (unknown) when the rate is 0.
    /// </summary>
    public static TimeSpan? TimeLeft(long remainingBytes, long downloadRate) {
        if (remainingBytes <= 0) {
            return TimeSpan.Zero;
        }

        if (downloadRate <= 0) {
            return null;
        }

        var seconds = Math.Ceiling((double)remainingBytes / downloadRate);
        return seconds >= TimeSpan.MaxValue.TotalSeconds ? null : TimeSpan.FromSeconds(seconds);
    }

    /// <summary>
    /// Bytes uploaded divided by bytes downloaded. A torrent seeded from files that were already there
    /// downloaded nothing, so its ratio counts against its size instead; with neither, it's 0.
    /// </summary>
    public static double Ratio(long uploaded, long downloaded, long size, bool complete) {
        if (uploaded <= 0) {
            return 0;
        }

        if (downloaded > 0) {
            return (double)uploaded / downloaded;
        }

        return complete && size > 0 ? (double)uploaded / size : 0;
    }

    /// <summary>
    /// Whether a state change means the download just finished. Only Downloading → Seeding does: a
    /// complete torrent restored at startup goes Hashing → Seeding, and that's not news.
    /// </summary>
    public static bool IsFinish(TorrentState oldState, TorrentState newState) =>
        oldState == TorrentState.Downloading && newState == TorrentState.Seeding;

    /// <summary>The status of a stopped torrent: its first hold in the order of the status table, or Queued.</summary>
    private static TorrentStatus Stopped(TorrentHolds holds, bool queued) {
        if (holds.HasFlag(TorrentHolds.NoSpace)) {
            return TorrentStatus.Error;
        }

        if (holds.HasFlag(TorrentHolds.Vpn)) {
            return TorrentStatus.BlockedByVpn;
        }

        if (holds.HasFlag(TorrentHolds.Metered)) {
            return TorrentStatus.PausedMetered;
        }

        if (holds.HasFlag(TorrentHolds.User)) {
            return TorrentStatus.Paused;
        }

        return queued ? TorrentStatus.Queued : TorrentStatus.Paused;
    }
}
