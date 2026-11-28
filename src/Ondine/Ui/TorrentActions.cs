using Oire.Ondine.Engine;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// What the Torrent menu's actions do with the chosen torrents, and what they say afterwards. Plain logic, so the
/// choices and the words can be tested without a window.
/// </summary>
internal static class TorrentActions {
    /// <summary>
    /// What Pause or resume does: resume when none of <paramref name="torrents"/> runs (each is paused, held or
    /// queued), pause them all otherwise.
    /// </summary>
    public static ToggleAction Toggle(IEnumerable<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        return torrents.All(IsStopped) ? ToggleAction.Resume : ToggleAction.Pause;
    }

    /// <summary>
    /// Whether a torrent doesn't run and would start if resumed: paused by the user, by a metered network or by the
    /// kill switch, stopped with an error (resuming clears it and tries again, a lack of space included), or
    /// waiting as Queued.
    /// </summary>
    public static bool IsStopped(TorrentInfo torrent) {
        ArgumentNullException.ThrowIfNull(torrent);
        return torrent.Status is TorrentStatus.Paused or TorrentStatus.PausedMetered or TorrentStatus.BlockedByVpn
            or TorrentStatus.Error or TorrentStatus.Queued;
    }

    /// <summary>"Paused Ubuntu 24.04", or "Paused 3 torrents" for several.</summary>
    public static string Paused(IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        return torrents.Count == 1
            ? _("Paused {0}", NameOf(torrents[0]))
            : _n("Paused {0} torrent", "Paused {0} torrents", torrents.Count, torrents.Count);
    }

    /// <summary>"Resumed Ubuntu 24.04", or "Resumed 3 torrents" for several.</summary>
    public static string Resumed(IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        return torrents.Count == 1
            ? _("Resumed {0}", NameOf(torrents[0]))
            : _n("Resumed {0} torrent", "Resumed {0} torrents", torrents.Count, torrents.Count);
    }

    /// <summary>What's said when a resume is refused because the kill switch is blocking.</summary>
    public static string ResumeBlocked => _("Resume blocked, your VPN is off");

    /// <summary>What's said when an action needs a torrent and none is selected.</summary>
    public static string NothingSelected => _("No torrent is selected.");

    /// <summary>What's said when Pause all or Resume all finds an empty list.</summary>
    public static string NoTorrents => _("There are no torrents.");

    /// <summary>
    /// What's said after resuming: <see cref="ResumeBlocked"/> when the kill switch refused it; otherwise the ones
    /// that run again, then the ones that still don't fit on their drive, each a sentence of its own.
    /// </summary>
    /// <param name="results">Each torrent the user resumed, with what came of it.</param>
    public static string ResumeReport(IReadOnlyList<(TorrentInfo Torrent, ResumeResult Result)> results) {
        ArgumentNullException.ThrowIfNull(results);
        if (results.Any(static result => result.Result == ResumeResult.BlockedByVpn)) {
            return ResumeBlocked;
        }

        List<string> sentences = [];
        var resumed = Of(results, ResumeResult.Resumed);
        if (resumed.Count > 0) {
            sentences.Add(Resumed(resumed));
        }

        var noSpace = Of(results, ResumeResult.NotEnoughSpace);
        if (noSpace.Count == 1) {
            sentences.Add(_("Can't resume {0}: not enough disk space", NameOf(noSpace[0])));
        } else if (noSpace.Count > 1) {
            sentences.Add(_n("Can't resume {0} torrent: not enough disk space",
                "Can't resume {0} torrents: not enough disk space", noSpace.Count, noSpace.Count));
        }

        return String.Join(". ", sentences);
    }

    /// <summary>
    /// "Removed Ubuntu 24.04", "Removed Ubuntu 24.04 and its files", or "Removed 3 torrents" (and "and their
    /// files") for several.
    /// </summary>
    public static string Removed(IReadOnlyList<TorrentInfo> torrents, bool deleteFiles) {
        ArgumentNullException.ThrowIfNull(torrents);
        return (torrents.Count, deleteFiles) switch {
            (1, false) => _("Removed {0}", NameOf(torrents[0])),
            (1, true) => _("Removed {0} and its files", NameOf(torrents[0])),
            (var count, false) => _n("Removed {0} torrent", "Removed {0} torrents", count, count),
            (var count, true) => _n("Removed {0} torrent and its files", "Removed {0} torrents and their files", count,
                count),
        };
    }

    /// <summary>The message when some torrents couldn't be paused, one name per line.</summary>
    public static string PauseFailed(IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        return torrents.Count == 1
            ? _("Can't pause {0}.", NameOf(torrents[0]))
            : _n("{0} torrent couldn't be paused:", "{0} torrents couldn't be paused:", torrents.Count,
                torrents.Count) + "\n" + String.Join("\n", torrents.Select(NameOf));
    }

    /// <summary>The message when some torrents couldn't be resumed, one name per line.</summary>
    public static string ResumeFailed(IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        return torrents.Count == 1
            ? _("Can't resume {0}.", NameOf(torrents[0]))
            : _n("{0} torrent couldn't be resumed:", "{0} torrents couldn't be resumed:", torrents.Count,
                torrents.Count) + "\n" + String.Join("\n", torrents.Select(NameOf));
    }

    /// <summary>The message when some torrents couldn't be removed, one name per line.</summary>
    public static string RemoveFailed(IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        return torrents.Count == 1
            ? _("Can't remove {0}.", NameOf(torrents[0]))
            : _n("{0} torrent couldn't be removed:", "{0} torrents couldn't be removed:", torrents.Count,
                torrents.Count) + "\n" + String.Join("\n", torrents.Select(NameOf));
    }

    /// <summary>
    /// The message when a torrent was removed but some of its files couldn't be deleted, most often because another
    /// program has them open.
    /// </summary>
    public static string FilesLeft(int count) => _n(
        "{0} file couldn't be deleted. Another program may be using it; close it, then delete the file yourself.",
        "{0} files couldn't be deleted. Another program may be using them; close it, then delete the files yourself.",
        count, count);

    /// <summary>The message when a torrent's details couldn't be read.</summary>
    public static string DetailsFailed(TorrentInfo torrent) => _("Can't show the details of {0}.", NameOf(torrent));

    /// <summary>What's said when a torrent was removed before its details could be shown.</summary>
    public static string Gone(TorrentInfo torrent) {
        ArgumentNullException.ThrowIfNull(torrent);
        return String.IsNullOrWhiteSpace(torrent.Name)
            ? _("That torrent is no longer in the list.")
            : _("{0} is no longer in the list.", torrent.Name);
    }

    /// <summary>The message when a torrent's folder isn't there any more.</summary>
    public static string FolderMissing(string folder) => _("The folder {0} doesn't exist.", folder);

    /// <summary>The message when Windows couldn't open a folder that exists.</summary>
    public static string FolderNotOpened(string folder) => _("Can't open the folder {0}.", folder);

    /// <summary>A torrent's name in a sentence, or "a torrent" while a magnet link has none yet.</summary>
    public static string NameOf(TorrentInfo torrent) {
        ArgumentNullException.ThrowIfNull(torrent);
        return String.IsNullOrWhiteSpace(torrent.Name) ? _("a torrent") : torrent.Name;
    }

    private static List<TorrentInfo> Of(IEnumerable<(TorrentInfo Torrent, ResumeResult Result)> results,
        ResumeResult wanted) =>
        [.. results.Where(result => result.Result == wanted).Select(static result => result.Torrent)];
}
