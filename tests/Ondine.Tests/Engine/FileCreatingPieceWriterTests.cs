using AwesomeAssertions;
using MonoTorrent;
using MonoTorrent.PieceWriter;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// <see cref="FileCreatingPieceWriter"/> over MonoTorrent's own <see cref="DiskWriter"/>, called as MonoTorrent
/// calls it: from one thread with a synchronization context, many writes to one file at once.
/// </summary>
public sealed class FileCreatingPieceWriterTests: IDisposable {
    private const int BlockSize = 16 * 1024;
    private const int Blocks = 64;
    private const int Rounds = 100;
    private const long Large = 4L * 1024 * 1024;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
    private readonly DiskThread _disk = new();

    public FileCreatingPieceWriterTests() {
        Directory.CreateDirectory(_folder);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WritesSideBySideToANewFile_AllReachIt(bool preallocate) {
        // MonoTorrent's writer alone wipes, now and then, a block written while another write is making the file.
        // The file is deleted after each round, so each round makes it again after it was closed.
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => preallocate);
        var file = new FakeTorrentFile(Path.Combine(_folder, "sub", "data.bin"), (long)BlockSize * Blocks);

        for (var round = 0; round < Rounds; round++) {
            var data = new byte[file.Length];
            Random.Shared.NextBytes(data);

            await _disk.RunAsync(async () => {
                var writes = new List<Task>();

                for (var block = 0; block < Blocks; block++) {
                    var offset = block * BlockSize;
                    writes.Add(writer.WriteAsync(file, offset, data.AsMemory(offset, BlockSize)).AsTask());
                }

                await Task.WhenAll(writes);
                await writer.CloseAsync(file);
            });

            var written = await File.ReadAllBytesAsync(file.FullPath, TestContext.Current.CancellationToken);
            written.Should().Equal(data, $"round {round}");
            File.Delete(file.FullPath);
        }
    }

    [Fact]
    public async Task WithPreallocation_ANewFileTakesItsFullSizeOnDisk() {
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => true);
        var file = new FakeTorrentFile(Path.Combine(_folder, "sub", "reserved.bin"), Large);
        var block = Block(1);

        await WriteAndCloseAsync(writer, file, 0, block);

        FileAllocation.IsSparse(file.FullPath).Should().BeFalse();
        FileAllocation.AllocatedSize(file.FullPath).Should().BeGreaterThanOrEqualTo(Large);
        var written = await File.ReadAllBytesAsync(file.FullPath, TestContext.Current.CancellationToken);
        written.Should().HaveCount((int)Large);
        written.AsSpan(0, BlockSize).ToArray().Should().Equal(block);
        written.AsSpan(BlockSize).ContainsAnyExcept((byte)0).Should().BeFalse("the rest of the file reads as zeros");
    }

    [Fact]
    public async Task WithoutPreallocation_ANewFileIsSparse() {
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => false);
        var file = new FakeTorrentFile(Path.Combine(_folder, "sparse.bin"), Large);

        await WriteAndCloseAsync(writer, file, 0, Block(1));

        FileAllocation.IsSparse(file.FullPath).Should().BeTrue();
        FileAllocation.AllocatedSize(file.FullPath).Should().BeLessThan(Large);
    }

    [Fact]
    public async Task WithPreallocation_ASkippedFileIsStillSparse() {
        // A piece that ends in a skipped file writes its last bytes there; the space check never counted it.
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => true);
        var file = new FakeTorrentFile(Path.Combine(_folder, "skipped.bin"), Large, Priority.DoNotDownload);
        var block = Block(7);

        await WriteAndCloseAsync(writer, file, 0, block);

        FileAllocation.IsSparse(file.FullPath).Should().BeTrue();
        FileAllocation.AllocatedSize(file.FullPath).Should().BeLessThan(Large);
        var written = await File.ReadAllBytesAsync(file.FullPath, TestContext.Current.CancellationToken);
        written.AsSpan(0, BlockSize).ToArray().Should().Equal(block);
    }

    [Fact]
    public async Task ThePreallocationChoice_IsReadAsEachFileIsCreated() {
        var preallocate = false;
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => preallocate);
        var sparse = new FakeTorrentFile(Path.Combine(_folder, "first.bin"), Large);
        var reserved = new FakeTorrentFile(Path.Combine(_folder, "second.bin"), Large);

        await WriteAndCloseAsync(writer, sparse, 0, Block(1));
        preallocate = true;
        await WriteAndCloseAsync(writer, reserved, 0, Block(2));
        // Changing it again doesn't touch the files already made.
        preallocate = false;
        await WriteAndCloseAsync(writer, reserved, BlockSize, Block(3));

        FileAllocation.IsSparse(sparse.FullPath).Should().BeTrue();
        FileAllocation.IsSparse(reserved.FullPath).Should().BeFalse();
        FileAllocation.AllocatedSize(reserved.FullPath).Should().BeGreaterThanOrEqualTo(Large);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileAlreadyThere_IsLeftAsItIs(bool preallocate) {
        // A download resumed from an earlier session: part of the file is on disk, shorter than its full size.
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => preallocate);
        var file = new FakeTorrentFile(Path.Combine(_folder, "resumed.bin"), Large);
        var earlier = Block(4);
        await File.WriteAllBytesAsync(file.FullPath, earlier, TestContext.Current.CancellationToken);
        var block = Block(5);

        await WriteAndCloseAsync(writer, file, BlockSize, block);

        FileAllocation.IsSparse(file.FullPath).Should().BeFalse("an existing file isn't made sparse");
        var written = await File.ReadAllBytesAsync(file.FullPath, TestContext.Current.CancellationToken);
        written.Should().HaveCount(2 * BlockSize, "an existing file isn't given its full size");
        written.AsSpan(0, BlockSize).ToArray().Should().Equal(earlier);
        written.AsSpan(BlockSize).ToArray().Should().Equal(block);
    }

    [Fact]
    public async Task AFileThatDoesntFit_FailsTheWriteAndIsDeleted() {
        // Far more than any disk the tests run on has free.
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => true);
        var file = new FakeTorrentFile(Path.Combine(_folder, "huge.bin"), 8L * 1024 * 1024 * 1024 * 1024);

        var write = () => _disk.RunAsync(async () => await writer.WriteAsync(file, 0, Block(6)));

        await write.Should().ThrowAsync<IOException>();
        File.Exists(file.FullPath).Should().BeFalse();
        // The next write tries again rather than going on with a file that was never made.
        await write.Should().ThrowAsync<IOException>();
        File.Exists(file.FullPath).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWriteToAFileThatCantBeMade_FailsWithTheWritersError(bool preallocate) {
        using var writer = new FileCreatingPieceWriter(new DiskWriter(), () => preallocate);
        var blocker = Path.Combine(_folder, "blocker");
        await File.WriteAllTextAsync(blocker, "a file where a folder should be", TestContext.Current.CancellationToken);
        var file = new FakeTorrentFile(Path.Combine(blocker, "data.bin"), BlockSize);

        var write = () => _disk.RunAsync(async () => await writer.WriteAsync(file, 0, new byte[BlockSize]));

        await write.Should().ThrowAsync<IOException>();
    }

    public void Dispose() {
        _disk.Dispose();

        try {
            Directory.Delete(_folder, recursive: true);
        } catch (IOException) {
            // Left for the system's temporary-file cleanup.
        }
    }

    /// <summary>A block filled with <paramref name="value"/>.</summary>
    private static byte[] Block(byte value) {
        var block = new byte[BlockSize];
        Array.Fill(block, value);
        return block;
    }

    private Task WriteAndCloseAsync(FileCreatingPieceWriter writer, FakeTorrentFile file, long offset, byte[] data) =>
        _disk.RunAsync(async () => {
            await writer.WriteAsync(file, offset, data);
            await writer.CloseAsync(file);
        });
}
