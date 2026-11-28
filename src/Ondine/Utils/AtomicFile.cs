namespace Oire.Ondine.Utils;

/// <summary>
/// Writes a file so a crash or a failure halfway never leaves it half written: what <c>settings.json</c>,
/// <c>torrents.json</c> and the <c>.torrent</c> copies are saved with.
/// </summary>
internal static class AtomicFile {
    /// <summary>
    /// Writes <paramref name="contents"/> to a temporary file beside <paramref name="path"/>, flushed to the disk,
    /// then moves it over <paramref name="path"/>, so a failure leaves the previous file whole and no temporary file
    /// behind. The folder is made when it's missing.
    /// </summary>
    /// <exception cref="IOException">The file couldn't be written or moved.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder can't be written.</exception>
    public static void Write(string path, byte[] contents) {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(contents);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";

        try {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                stream.Write(contents);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        } catch {
            try {
                File.Delete(temporary);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                // The temporary file stays; the original error is the one that matters.
            }

            throw;
        }
    }
}
