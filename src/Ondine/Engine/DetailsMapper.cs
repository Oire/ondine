using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.Trackers;

namespace Oire.Ondine.Engine;

/// <summary>
/// Turns MonoTorrent's view of one torrent into the Details dialog's records: <see cref="TorrentDetails"/> with its
/// trackers and files, and <see cref="PeerDetails"/> for each connected peer. Nothing outside <c>Engine/</c> sees
/// MonoTorrent's types.
/// </summary>
internal static class DetailsMapper {
    /// <summary>The details of <paramref name="entry"/>'s torrent as they are now.</summary>
    public static TorrentDetails Details(TorrentEntry entry) {
        ArgumentNullException.ThrowIfNull(entry);
        var manager = entry.Manager;

        return new TorrentDetails {
            Id = entry.Id,
            Name = manager.Name,
            SavePath = manager.SavePath,
            Size = TorrentService.Wanted(manager).Size,
            Added = entry.Added,
            InfoHash = entry.Id,
            Comment = manager.Torrent?.Comment ?? "",
            HasMetadata = manager.HasMetadata,
            Trackers = Trackers(manager.TrackerManager.Tiers),
            Files = manager.HasMetadata ? Files(manager.Files) : [],
        };
    }

    /// <summary>Every tracker of <paramref name="tiers"/>, tier by tier.</summary>
    public static IReadOnlyList<TrackerDetails> Trackers(IEnumerable<TrackerTier> tiers) {
        ArgumentNullException.ThrowIfNull(tiers);

        return [
            .. tiers.SelectMany(static tier => tier.Trackers).Select(static tracker => new TrackerDetails(
                tracker.Uri.OriginalString,
                StatusOf(tracker.Status),
                MessageOf(tracker.FailureMessage, tracker.WarningMessage)
            )),
        ];
    }

    /// <summary>Every file, sorted by its path inside the torrent.</summary>
    public static IReadOnlyList<FileDetails> Files(IEnumerable<ITorrentManagerFile> files) {
        ArgumentNullException.ThrowIfNull(files);

        return Sorted(files.Select(static file => new FileDetails(
            file.Path,
            file.Length,
            Progress(file.BytesDownloaded(), file.Length),
            file.Priority == Priority.DoNotDownload
        )));
    }

    /// <summary><paramref name="files"/> sorted by their paths, each folder's files together.</summary>
    public static IReadOnlyList<FileDetails> Sorted(IEnumerable<FileDetails> files) =>
        [.. files.OrderBy(static file => file.Path, FilePathComparer.Instance)];

    /// <summary>Every connected peer, sorted by address, so a reload keeps them in the same order.</summary>
    public static IReadOnlyList<PeerDetails> Peers(IEnumerable<PeerId> peers) {
        ArgumentNullException.ThrowIfNull(peers);

        return [
            .. peers.Select(static peer => new PeerDetails {
                Address = Address(peer.Uri),
                Client = ClientName(peer.ClientApp.Client, peer.ClientApp.ShortId),
                Direction = peer.ConnectionDirection == Direction.Incoming
                    ? PeerDirection.Incoming
                    : PeerDirection.Outgoing,
                Progress = peer.IsSeeder ? 1 : PeerProgress(peer.BitField.PercentComplete),
                DownloadRate = peer.Monitor.DownloadRate,
                UploadRate = peer.Monitor.UploadRate,
                IsSeed = peer.IsSeeder,
            }).OrderBy(static peer => peer.Address, StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Where a peer is, from its connection address: "203.0.113.5:51413" for MonoTorrent's <c>ipv4://</c> and
    /// "[2001:db8::1]:6881" for its <c>ipv6://</c>; any other address, a web seed's, as it is.
    /// </summary>
    public static string Address(Uri uri) {
        ArgumentNullException.ThrowIfNull(uri);

        return uri.Scheme is "ipv4" or "ipv6" && uri.Port >= 0 ? $"{uri.Host}:{uri.Port}" : uri.OriginalString;
    }

    /// <summary>
    /// A peer's program, as MonoTorrent read it from its peer ID: its name, or the short ID when MonoTorrent
    /// doesn't know the program, or an empty string.
    /// </summary>
    public static string ClientName(ClientApp client, string? shortId) => client == ClientApp.Unknown
        ? shortId?.Trim() ?? ""
        : client.ToString();

    /// <summary>Ondine's word for a tracker's state.</summary>
    public static TrackerStatus StatusOf(TrackerState state) => state switch {
        TrackerState.Connecting => TrackerStatus.Connecting,
        TrackerState.Ok => TrackerStatus.Working,
        TrackerState.Offline => TrackerStatus.Offline,
        TrackerState.InvalidResponse => TrackerStatus.InvalidResponse,
        _ => TrackerStatus.NotContacted,
    };

    /// <summary>The tracker's failure message, else its warning, else null.</summary>
    public static string? MessageOf(string? failure, string? warning) =>
        !String.IsNullOrWhiteSpace(failure) ? failure.Trim()
        : !String.IsNullOrWhiteSpace(warning) ? warning.Trim()
        : null;

    /// <summary>How much of a file is downloaded, from 0 to 1; an empty file is complete.</summary>
    public static double Progress(long downloaded, long length) =>
        length <= 0 ? 1 : Math.Clamp((double)downloaded / length, 0, 1);

    /// <summary>A peer's share of the pieces, from MonoTorrent's percentage, from 0 to 1.</summary>
    /// <remarks>A peer whose bit field is still empty has a percentage that isn't a number; it counts as none.</remarks>
    public static double PeerProgress(double percentComplete) =>
        Double.IsFinite(percentComplete) ? Math.Clamp(percentComplete / 100, 0, 1) : 0;
}
