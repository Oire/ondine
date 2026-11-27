using Oire.Ondine.Engine;
using Oire.Ondine.Services;

namespace Oire.Ondine.Ui;

/// <summary>
/// What the Add torrent dialog asks about one torrent, when "Ask where to save and which files" is on.
/// </summary>
/// <param name="Request">The magnet link or torrent file to add.</param>
/// <param name="Name">The torrent's name, as far as it's known before adding it.</param>
/// <param name="Files">A torrent file's files, or null for a magnet link, whose files aren't known yet.</param>
/// <param name="Position">Which of the torrents added together this is, from 1.</param>
/// <param name="Count">How many torrents are added together.</param>
/// <param name="Folder">The folder offered to save in.</param>
internal sealed record AddPrompt(
    AddRequest Request,
    string Name,
    IReadOnlyList<TorrentFileEntry>? Files,
    int Position,
    int Count,
    string Folder
);
