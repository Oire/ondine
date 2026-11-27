using Serilog;

namespace Oire.Ondine.Engine;

/// <summary>The free space Windows reports through <see cref="DriveInfo.AvailableFreeSpace"/>.</summary>
internal sealed class DriveFreeSpaceSource: IFreeSpaceSource {
    private static readonly ILogger Logger = Log.ForContext<DriveFreeSpaceSource>();

    public long? GetAvailableFreeSpace(string folder) {
        try {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));

            if (String.IsNullOrEmpty(root)) {
                return null;
            }

            return new DriveInfo(root).AvailableFreeSpace;
        } catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) {
            Logger.Warning(ex, "Free space unknown for {Folder}", folder);
            return null;
        }
    }
}
