using Oire.Ondine.Engine;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// The question before removing torrents: remove and keep the files (the default), remove and delete the files, or
/// cancel. Escape and the close button mean Cancel.
/// </summary>
internal static class RemoveConfirmation {
    /// <summary>How many names the question lists before "and 4 more".</summary>
    public const int MaxNames = 10;

    /// <summary>
    /// The dialog for <paramref name="torrents"/>, not shown. On Windows its custom labels make it a native task
    /// dialog.
    /// </summary>
    public static MessageDialog Create(Window? parent, IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        var dialog = new MessageDialog(
            parent,
            Message(torrents),
            _n("Remove torrent", "Remove torrents", torrents.Count),
            // Yes, the first button, is the default: it keeps the files.
            MessageDialogStyle.YesNo | MessageDialogStyle.Cancel | MessageDialogStyle.Center
        );
        dialog.YesLabel = _("&Remove, keep files");
        dialog.NoLabel = _("Remove and &delete files");
        dialog.CancelLabel = _("Cancel");
        return dialog;
    }

    /// <summary>
    /// "Do you really want to remove Ubuntu 24.04?" for one torrent; for several, "Do you really want to remove
    /// these 3 torrents?" and their names, one per line, the first <see cref="MaxNames"/> and then "and 4 more".
    /// </summary>
    public static string Message(IReadOnlyList<TorrentInfo> torrents) {
        ArgumentNullException.ThrowIfNull(torrents);
        if (torrents.Count == 0) {
            throw new ArgumentException("There's nothing to remove.", nameof(torrents));
        }

        if (torrents.Count == 1) {
            return _("Do you really want to remove {0}?", TorrentActions.NameOf(torrents[0]));
        }

        List<string> lines = [
            _n("Do you really want to remove this {0} torrent?", "Do you really want to remove these {0} torrents?",
                torrents.Count, torrents.Count),
            .. torrents.Take(MaxNames).Select(static torrent => Columns.Cell(torrent, ColumnId.Name)),
        ];

        var more = torrents.Count - MaxNames;
        if (more > 0) {
            lines.Add(_n("and {0} more", "and {0} more", more, more));
        }

        return String.Join("\n", lines);
    }

    /// <summary>What the id of the button that closed the dialog means.</summary>
    public static RemoveChoice ChoiceFor(int id) =>
        id == StandardId.Yes ? RemoveChoice.Keep
        : id == StandardId.No ? RemoveChoice.Delete
        : RemoveChoice.Cancel;
}
