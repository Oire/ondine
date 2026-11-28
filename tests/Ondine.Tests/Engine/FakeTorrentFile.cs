using MonoTorrent;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// A file of a torrent, with only what MonoTorrent's disk writer and Ondine's file creation read from it: its
/// path, length and priority.
/// </summary>
internal sealed class FakeTorrentFile(string fullPath, long length, Priority priority = Priority.Normal)
    : ITorrentManagerFile {
    public string FullPath { get; } = fullPath;

    public long Length { get; } = length;

    public string Path => System.IO.Path.GetFileName(FullPath);

    public string DownloadCompleteFullPath => FullPath;

    public string DownloadIncompleteFullPath => FullPath;

    public Priority Priority { get; } = priority;

    public ReadOnlyBitField BitField => throw new NotSupportedException();

    public int StartPieceIndex => 0;

    public int EndPieceIndex => 0;

    public int PieceCount => 1;

    public long Padding => 0;

    public long OffsetInTorrent => 0;

    public MerkleRoot PiecesRoot => default;
}
