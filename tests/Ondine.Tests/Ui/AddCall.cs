using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>One add the interface asked <see cref="FakeTorrentService"/> for.</summary>
/// <param name="Kind">A magnet link or a torrent file.</param>
/// <param name="Value">The link, or the file's path.</param>
/// <param name="Folder">The folder to save in.</param>
/// <param name="SkippedFiles">The indexes of the files not to download, or null.</param>
internal sealed record AddCall(AddRequestKind Kind, string Value, string Folder, IReadOnlySet<int>? SkippedFiles);
