using Microsoft.Win32.SafeHandles;
using MonoTorrent;
using MonoTorrent.PieceWriter;
using ReusableTasks;

namespace Oire.Ondine.Engine;

/// <summary>
/// MonoTorrent's <see cref="DiskWriter"/>, with each file created once, before anything is written to it, and
/// given its full size on disk when space is to be reserved.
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
/// Here every write to a file waits for one creation of it, so no write ever runs while a file is being made.
/// The creation is forgotten when the file is closed or moved, so a file deleted meanwhile is made again, and
/// when it failed, so the next write tries again.
/// </para>
/// <para>
/// <see cref="DiskWriter"/> always makes a data file sparse: the engine's <see cref="FileCreationOptions"/> only
/// reach files of zero length. So when <paramref name="preallocate"/> says so, asked as each file is created, the
/// file is made here instead: a normal file whose length is set to its full size, which makes the file system
/// allocate all of it at once. <see cref="DiskWriter"/> then finds the file there and opens it as it is. A file
/// that doesn't fit fails the write with the file system's error, and is deleted. Otherwise the file is made by
/// <see cref="DiskWriter.CreateAsync"/>, sparse and marked as zeros. A file that's already there is left alone.
/// </para>
/// <para>
/// A skipped file (<see cref="Priority.DoNotDownload"/>) is always made sparse. MonoTorrent writes a block to
/// every file it spans, whatever their priority, so a piece that ends in a skipped neighbour writes a few bytes
/// into it; the space check leaves skipped files out, so reserving all of one would fill the disk it promised
/// had room.
/// </para>
/// <para>
/// Windows writes the zeros of a preallocated file lazily: a write that lands past what was written so far first
/// fills the gap, so the first write far into a big file takes longer.
/// </para>
/// </remarks>
/// <param name="inner">MonoTorrent's disk writer.</param>
/// <param name="preallocate">Whether a file created now gets its full size on disk.</param>
internal sealed class FileCreatingPieceWriter(IPieceWriter inner, Func<bool> preallocate): IPieceWriter {
    private readonly Func<bool> _preallocate = preallocate ?? throw new ArgumentNullException(nameof(preallocate));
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
            if (!_creations.TryGetValue(file.FullPath, out var creation) || creation.IsFaulted) {
                creation = MakeAsync(file);
                _creations[file.FullPath] = creation;
            }

            return creation;
        }
    }

    /// <summary>
    /// Creates <paramref name="file"/> when it's missing, preallocated or sparse as asked now; a skipped file is
    /// always sparse.
    /// </summary>
    private async Task MakeAsync(ITorrentManagerFile file) {
        if (_preallocate() && file.Priority != Priority.DoNotDownload) {
            await Task.Run(() => Preallocate(file));
        } else {
            await CreateSparseQuietlyAsync(file);
        }
    }

    /// <summary>
    /// Creates <paramref name="file"/> sparse when it's missing. A file that can't be made isn't an error here:
    /// the write that follows fails on it and reports why, and the torrent stops with that error.
    /// </summary>
    private async Task CreateSparseQuietlyAsync(ITorrentManagerFile file) {
        try {
            await inner.CreateAsync(file, FileCreationOptions.PreferSparse);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // The write reports it.
        }
    }

    /// <summary>
    /// Creates <paramref name="file"/> at its full size when it's missing. The length of a normal file is
    /// allocated as it's set, so a disk without the room fails here, and the half-made file is deleted.
    /// </summary>
    private static void Preallocate(ITorrentManagerFile file) {
        var path = file.FullPath;

        if (File.Exists(path)) {
            return;
        }

        if (Path.GetDirectoryName(path) is { Length: > 0 } parent) {
            Directory.CreateDirectory(parent);
        }

        SafeFileHandle handle;

        try {
            handle = File.OpenHandle(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        } catch (IOException) when (File.Exists(path)) {
            // Made meanwhile by someone else: it's left alone like any file already there.
            return;
        }

        try {
            using (handle) {
                RandomAccess.SetLength(handle, file.Length);
            }
        } catch {
            DeleteQuietly(path);
            throw;
        }
    }

    private static void DeleteQuietly(string path) {
        try {
            File.Delete(path);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // The write's error says what went wrong; a file left behind is used as it is, unreserved.
        }
    }

    private void Forget(ITorrentManagerFile file) {
        lock (_lock) {
            _creations.Remove(file.FullPath);
        }
    }
}
