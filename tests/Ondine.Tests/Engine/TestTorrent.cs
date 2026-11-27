namespace Oire.Ondine.Tests.Engine;

/// <summary>A torrent made by <see cref="TestTorrents"/>.</summary>
/// <param name="TorrentPath">The torrent file.</param>
/// <param name="DataFolder">The torrent's own folder, holding its complete data.</param>
/// <param name="Id">The info hash as <c>TorrentService</c> writes it.</param>
/// <param name="MagnetLink">A magnet link to the same torrent.</param>
/// <param name="Metadata">The torrent file's bytes.</param>
internal sealed record TestTorrent(string TorrentPath, string DataFolder, string Id, string MagnetLink, byte[] Metadata);
