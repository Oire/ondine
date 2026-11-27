namespace Oire.Ondine.Engine;

/// <summary>One file of a torrent file, before it's added.</summary>
/// <param name="Index">The file's position in the torrent, as <c>skippedFiles</c> names it.</param>
/// <param name="Path">The path inside the torrent's folder.</param>
/// <param name="Size">The size in bytes.</param>
internal sealed record TorrentFileEntry(int Index, string Path, long Size);
