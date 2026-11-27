using Oire.Ondine.Engine;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// The torrent list's columns: their headings, their labels in the Sort by menu, and what each shows for a
/// torrent. Which are shown, and in what order, comes from <c>AppSettings.View</c>.
/// </summary>
internal static class Columns {
    /// <summary>
    /// The width a column is fitted with: wxWidgets' <c>wxLIST_AUTOSIZE_USEHEADER</c>, which fits it to its
    /// heading, so no heading is cut off while the list is empty. It stretches the last column over the rest of
    /// the list, so a list's columns are fitted once they all exist, with a spare one last.
    /// </summary>
    public const int FitHeading = -2;

    /// <summary>
    /// The columns to show for <paramref name="visible"/>, as settings keep them: Name first, since it can't be
    /// hidden or moved and screen readers read a row's first column first, then the rest in their order, each
    /// once.
    /// </summary>
    public static IReadOnlyList<ColumnId> Arrange(IEnumerable<ColumnId>? visible) =>
        [ColumnId.Name, .. (visible ?? []).Where(static id => id != ColumnId.Name && Enum.IsDefined(id)).Distinct()];

    /// <summary>The column's heading in the list.</summary>
    public static string Heading(ColumnId column) => column switch {
        ColumnId.Name => _("Name"),
        ColumnId.Status => _("Status"),
        ColumnId.Progress => _("Progress"),
        ColumnId.Size => _("Size"),
        ColumnId.DownloadSpeed => _("Download speed"),
        ColumnId.UploadSpeed => _("Upload speed"),
        ColumnId.Seeds => _("Seeds"),
        ColumnId.Peers => _("Peers"),
        ColumnId.TimeLeft => _("Time left"),
        _ => _("Ratio"),
    };

    /// <summary>
    /// The column's item in View, then Sort by. The mnemonics differ from each other and from the submenu's
    /// other items (Added order, Ascending, Descending).
    /// </summary>
    public static string MenuLabel(ColumnId column) => column switch {
        ColumnId.Name => _("&Name"),
        ColumnId.Status => _("S&tatus"),
        ColumnId.Progress => _("&Progress"),
        ColumnId.Size => _("Si&ze"),
        ColumnId.DownloadSpeed => _("&Download speed"),
        ColumnId.UploadSpeed => _("&Upload speed"),
        ColumnId.Seeds => _("S&eeds"),
        ColumnId.Peers => _("Pee&rs"),
        ColumnId.TimeLeft => _("Time &left"),
        _ => _("Rat&io"),
    };

    /// <summary>What the column shows for <paramref name="torrent"/>.</summary>
    public static string Cell(TorrentInfo torrent, ColumnId column) {
        ArgumentNullException.ThrowIfNull(torrent);

        return column switch {
            ColumnId.Name => torrent.Name.Length > 0 ? torrent.Name : _("Name not known yet"),
            ColumnId.Status => Formatting.Status(torrent),
            ColumnId.Progress => Formatting.Percent(torrent.Progress),
            // A magnet link's size is 0 until its details arrive.
            ColumnId.Size => torrent.Size == 0 && torrent.Status == TorrentStatus.FetchingDetails
                ? _("Unknown")
                : Formatting.Size(torrent.Size),
            ColumnId.DownloadSpeed => Formatting.Speed(torrent.DownloadRate),
            ColumnId.UploadSpeed => Formatting.Speed(torrent.UploadRate),
            ColumnId.Seeds => Swarm(torrent.SeedsConnected, torrent.SeedsTotal),
            ColumnId.Peers => Swarm(torrent.PeersConnected, torrent.PeersTotal),
            // Nothing is left to download once it's complete.
            ColumnId.TimeLeft => torrent.IsComplete ? String.Empty : Formatting.TimeLeft(torrent.TimeLeft),
            _ => Formatting.Ratio(torrent.Ratio),
        };
    }

    /// <summary>The connected peers, and those in the whole swarm when a tracker said: "3 of 120".</summary>
    private static string Swarm(int connected, int? total) => total is { } swarm
        // TRANSLATORS: Connected seeds or peers, then how many the whole swarm has: "3 of 120".
        ? _("{0} of {1}", Formatting.Count(connected), Formatting.Count(swarm))
        : Formatting.Count(connected);
}
