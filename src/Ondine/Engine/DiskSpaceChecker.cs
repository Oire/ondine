namespace Oire.Ondine.Engine;

/// <summary>
/// Decides whether a torrent's files fit in the free space of their drive, when "Reserve disk space when
/// adding" is on. Files take their full size as soon as they're created then (see
/// <see cref="FileCreatingPieceWriter"/>), so a torrent that doesn't fit would fill the disk.
/// </summary>
/// <remarks>Thread-safe: the only state is the on/off flag.</remarks>
internal sealed class DiskSpaceChecker {
    private readonly IFreeSpaceSource _freeSpace;
    private volatile bool _enabled;

    public DiskSpaceChecker(IFreeSpaceSource freeSpace, bool enabled) {
        _freeSpace = freeSpace ?? throw new ArgumentNullException(nameof(freeSpace));
        _enabled = enabled;
    }

    /// <summary>Whether torrents are checked at all; with it off, every torrent fits.</summary>
    public bool Enabled {
        get => _enabled;
        set => _enabled = value;
    }

    /// <summary>The bytes still to download: each wanted file's size minus what of it is already on disk.</summary>
    /// <param name="files">Each wanted file's size, and the size of what's already on disk at its path.</param>
    public static long BytesStillNeeded(IEnumerable<(long Length, long OnDisk)> files) {
        ArgumentNullException.ThrowIfNull(files);

        return files.Sum(file => Math.Max(file.Length - Math.Clamp(file.OnDisk, 0, Math.Max(file.Length, 0)), 0));
    }

    /// <summary>The drive of <paramref name="folder"/> as the user knows it: <c>D:</c>, or a share's root.</summary>
    public static string DriveOf(string folder) {
        var root = Path.GetPathRoot(Path.GetFullPath(folder));
        return String.IsNullOrEmpty(root)
            ? folder
            : root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    /// <summary>Checks a torrent that needs <paramref name="bytesNeeded"/> more bytes in <paramref name="folder"/>.</summary>
    /// <param name="folder">The folder the torrent is saved in.</param>
    /// <param name="bytesNeeded">The bytes it still has to download, from <see cref="BytesStillNeeded"/>.</param>
    /// <param name="bytesReserved">
    /// The bytes other torrents on the same drive still need, so torrents added together are checked
    /// against the space left after the ones before them.
    /// </param>
    /// <returns>
    /// Null when it fits, when the check is off, or when the free space can't be told; otherwise the
    /// shortage.
    /// </returns>
    public DiskSpaceShortage? Check(string folder, long bytesNeeded, long bytesReserved = 0) {
        ArgumentException.ThrowIfNullOrEmpty(folder);

        if (!_enabled || bytesNeeded <= 0) {
            return null;
        }

        var free = _freeSpace.GetAvailableFreeSpace(folder);

        if (free is null) {
            return null;
        }

        var left = Math.Max(free.Value - Math.Max(bytesReserved, 0), 0);
        return bytesNeeded <= left ? null : new DiskSpaceShortage(bytesNeeded, left, DriveOf(folder));
    }
}
