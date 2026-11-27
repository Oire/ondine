using Oire.Ondine.Engine;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// What Ondine says after adding torrents: the announcement for screen readers, and the message for the ones that
/// couldn't be added.
/// </summary>
internal static class AddMessages {
    /// <summary>
    /// The announcement after adding: "Added 3 torrents", "Already in the list: Ubuntu 24.04", "2 items were not
    /// torrents and were skipped", each a sentence of its own; empty when there's nothing to say.
    /// </summary>
    public static string Announcement(AddSummary summary) {
        ArgumentNullException.ThrowIfNull(summary);
        List<string> sentences = [];

        if (summary.Added.Count == 1) {
            sentences.Add(_("Added {0}", NameOf(summary.Added[0])));
        } else if (summary.Added.Count > 1) {
            sentences.Add(_n("Added {0} torrent", "Added {0} torrents", summary.Added.Count, summary.Added.Count));
        }

        if (summary.AlreadyPresent.Count == 1) {
            sentences.Add(_("Already in the list: {0}", NameOf(summary.AlreadyPresent[0])));
        } else if (summary.AlreadyPresent.Count > 1) {
            var present = summary.AlreadyPresent.Count;
            sentences.Add(_n("{0} torrent was already in the list", "{0} torrents were already in the list", present,
                present));
        }

        if (summary.Ignored > 0) {
            sentences.Add(_n("{0} item was not a torrent and was skipped",
                "{0} items were not torrents and were skipped", summary.Ignored, summary.Ignored));
        }

        return String.Join(". ", sentences);
    }

    /// <summary>
    /// The message for the torrents that couldn't be added, one reason per line, or null when every one could.
    /// </summary>
    public static string? Problems(AddSummary summary) {
        ArgumentNullException.ThrowIfNull(summary);
        var reasons = summary.Refused.Select(Reason).ToList();

        return reasons.Count switch {
            0 => null,
            1 => reasons[0],
            _ => _n("{0} torrent couldn't be added:", "{0} torrents couldn't be added:", reasons.Count, reasons.Count)
                + "\n" + String.Join("\n", reasons),
        };
    }

    /// <summary>
    /// Why one torrent couldn't be added: the service's reason, or for a lack of space "Not enough disk space for
    /// Ubuntu 24.04: needs 18 GB, 7 GB free on D:".
    /// </summary>
    public static string Reason(AddResult result) {
        ArgumentNullException.ThrowIfNull(result);

        return result.Outcome == AddOutcome.NotEnoughSpace
            ? _("Not enough disk space for {0}: needs {1}, {2} free on {3}", NameOf(result),
                Formatting.Size(result.BytesNeeded), Formatting.Size(result.BytesFree), result.Drive ?? "")
            : result.Reason ?? _("This torrent couldn't be added.");
    }

    private static string NameOf(AddResult result) =>
        String.IsNullOrWhiteSpace(result.Name) ? _("a torrent") : result.Name;
}
