using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Ui;

/// <summary>Makes <see cref="TorrentInfo"/> records for interface tests.</summary>
internal static class Torrents {
    /// <summary>A torrent with <paramref name="id"/> as its Id, and its name unless one is given.</summary>
    public static TorrentInfo Make(
        string id,
        TorrentStatus status = TorrentStatus.Downloading,
        string? name = null,
        long size = 1024,
        double progress = 0.5,
        bool isComplete = false,
        long downloadRate = 0,
        long uploadRate = 0,
        double ratio = 0,
        TimeSpan? timeLeft = null
    ) => new() {
        Id = id,
        Name = name ?? id,
        Status = status,
        Size = size,
        Progress = progress,
        IsComplete = isComplete,
        DownloadRate = downloadRate,
        UploadRate = uploadRate,
        Ratio = ratio,
        TimeLeft = timeLeft,
        SavePath = @"C:\Downloads",
    };

    /// <summary>Torrents with the given Ids, downloading, in that order.</summary>
    public static IReadOnlyList<TorrentInfo> Many(params string[] ids) => [.. ids.Select(static id => Make(id))];
}
