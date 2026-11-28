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
    /// the list, so a list's columns are fitted once they all exist, with a spare one last. The torrent list then
    /// widens each column to fit its <see cref="Samples"/>.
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

    /// <summary>
    /// The widest values <paramref name="column"/> typically shows, in the interface language: each status word,
    /// the longest number in each unit ("1023 MB", "99.9 KB/s"), "9,999 of 9,999", the longest forms of a time
    /// left, "Unknown". The list makes each column wide enough for these as well as its heading. Name has none:
    /// it's widened to fit the names themselves.
    /// </summary>
    public static IEnumerable<string> Samples(ColumnId column) => column switch {
        ColumnId.Name => [],
        ColumnId.Status => Enum.GetValues<TorrentStatus>().Select(Formatting.Status),
        ColumnId.Progress => [Formatting.Percent(0.999), Formatting.Percent(1)],
        // Bytes, then KB, MB, GB and TB.
        ColumnId.Size => [_("Unknown"), .. InEachUnit([1, Kilobyte, Megabyte, Gigabyte, Terabyte], Formatting.Size)],
        // KB/s, then MB/s.
        ColumnId.DownloadSpeed or ColumnId.UploadSpeed => InEachUnit([Kilobyte, Megabyte], Formatting.Speed),
        ColumnId.Seeds or ColumnId.Peers => [Swarm(9999, 9999)],
        ColumnId.TimeLeft => TimeLeftSamples(),
        _ => [Formatting.Ratio(99.99)],
    };

    private const long Kilobyte = EngineText.Kilobyte;
    private const long Megabyte = Kilobyte * EngineText.Kilobyte;
    private const long Gigabyte = Megabyte * EngineText.Kilobyte;
    private const long Terabyte = Gigabyte * EngineText.Kilobyte;

    /// <summary>
    /// The widest numbers each unit shows, written by <paramref name="format"/>: 1023, 99.9 and 9.99 of it. Digits
    /// may differ in width, and a decimal separator is narrower than a digit, so each form is measured.
    /// </summary>
    private static IEnumerable<string> InEachUnit(long[] units, Func<long, string> format) =>
        units.SelectMany(unit => new[] { 1023 * unit, (long)(99.9 * unit), (long)(9.99 * unit) }).Select(format);

    /// <summary>
    /// "Unknown", and a time left in each pair of units, with numbers that take each plural form in the languages
    /// Ondine has: one (1, 21), two (2, Hebrew's own), a few (22, 23) and many (11, 25).
    /// </summary>
    private static IEnumerable<string> TimeLeftSamples() {
        int[] numbers = [1, 2, 11, 21, 22, 23, 25];
        int[] hours = [1, 2, 11, 21, 22, 23];

        yield return Formatting.TimeLeft(null);
        foreach (var large in numbers) {
            foreach (var small in hours) {
                yield return Formatting.TimeLeft(new TimeSpan(large, small, 0, 0));
            }

            foreach (var small in numbers) {
                yield return Formatting.TimeLeft(new TimeSpan(0, Math.Min(large, 23), small, 0));
                yield return Formatting.TimeLeft(new TimeSpan(0, 0, large, small));
            }
        }
    }

    /// <summary>The connected peers, and those in the whole swarm when a tracker said: "3 of 120".</summary>
    private static string Swarm(int connected, int? total) => total is { } swarm
        // TRANSLATORS: Connected seeds or peers, then how many the whole swarm has: "3 of 120".
        ? _("{0} of {1}", Formatting.Count(connected), Formatting.Count(swarm))
        : Formatting.Count(connected);
}
