using MonoTorrent;
using MonoTorrent.PieceWriter;
using ReusableTasks;

namespace Oire.Ondine.Engine;

/// <summary>
/// MonoTorrent's <see cref="DiskWriter"/>, with each file created once, before anything is written to it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="DiskWriter"/> creates a missing file as it first opens it for a write, as a sparse file, and then
/// marks the whole file as zeros. Writes to one file can run side by side, each opening the file on its own, and
/// a second write that opens the file the first one has just made can land before the first one marks the file
/// as zeros: its data is then wiped. The piece was checked from the data received, not from the disk, so the
/// torrent finishes and seeds with a block of zeros in a file.
/// </para>
/// <para>
/// Here every write to a file waits for one creation of it (<see cref="DiskWriter.CreateAsync"/>, which makes
/// the same sparse file and marks it as zeros), so no write ever runs while a file is being made. The creation
/// is forgotten when the file is closed or moved, so a file deleted meanwhile is made again.
/// </para>
/// </remarks>
internal sealed class FileCreatingPieceWriter(IPieceWriter inner): IPieceWriter {
    private readonly Lock _lock = new();
    private readonly Dictionary<string, Task> _creations = new(StringComparer.OrdinalIgnoreCase);

    public int OpenFiles => inner.OpenFiles;

    public int MaximumOpenFiles => inner.MaximumOpenFiles;

    public async ReusableTask CloseAsync(ITorrentManagerFile file) {
        Forget(file);
        await inner.CloseAsync(file);
    }

    public ReusableTask<bool> CreateAsync(ITorrentManagerFile file, FileCreationOptions options) =>
        inner.CreateAsync(file, options);

    public ReusableTask<bool> ExistsAsync(ITorrentManagerFile file) => inner.ExistsAsync(file);

    public ReusableTask FlushAsync(ITorrentManagerFile file) => inner.FlushAsync(file);

    public ReusableTask<long?> GetLengthAsync(ITorrentManagerFile file) => inner.GetLengthAsync(file);

    public async ReusableTask MoveAsync(ITorrentManagerFile file, string fullPath, bool overwrite) {
        Forget(file);
        await inner.MoveAsync(file, fullPath, overwrite);
    }

    public ReusableTask<int> ReadAsync(ITorrentManagerFile file, long offset, Memory<byte> buffer) =>
        inner.ReadAsync(file, offset, buffer);

    public ReusableTask<bool> SetLengthAsync(ITorrentManagerFile file, long length) =>
        inner.SetLengthAsync(file, length);

    public ReusableTask SetMaximumOpenFilesAsync(int maximumOpenFiles) =>
        inner.SetMaximumOpenFilesAsync(maximumOpenFiles);

    public async ReusableTask WriteAsync(ITorrentManagerFile file, long offset, ReadOnlyMemory<byte> buffer) {
        // Awaited on MonoTorrent's disk thread, whose context the write needs, and resumed there.
        await CreationOf(file);
        await inner.WriteAsync(file, offset, buffer);
    }

    public void Dispose() => inner.Dispose();

    /// <summary>The one creation of <paramref name="file"/>, started by the first write to it.</summary>
    private Task CreationOf(ITorrentManagerFile file) {
        lock (_lock) {
            if (!_creations.TryGetValue(file.FullPath, out var creation)) {
                creation = CreateQuietlyAsync(file);
                _creations[file.FullPath] = creation;
            }

            return creation;
        }
    }

    /// <summary>
    /// Creates <paramref name="file"/> when it's missing. A file that can't be made isn't an error here: the write
    /// that follows fails on it and reports why, and the torrent stops with that error.
    /// </summary>
    private async Task CreateQuietlyAsync(ITorrentManagerFile file) {
        try {
            await inner.CreateAsync(file, FileCreationOptions.PreferSparse);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // The write reports it.
        }
    }

    private void Forget(ITorrentManagerFile file) {
        lock (_lock) {
            _creations.Remove(file.FullPath);
        }
    }
}
