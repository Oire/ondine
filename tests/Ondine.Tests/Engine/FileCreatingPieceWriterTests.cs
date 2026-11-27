using AwesomeAssertions;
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

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
    private readonly DiskThread _disk = new();

    public FileCreatingPieceWriterTests() {
        Directory.CreateDirectory(_folder);
    }

    [Fact]
    public async Task WritesSideBySideToANewFile_AllReachIt() {
        // MonoTorrent's writer alone wipes, now and then, a block written while another write is making the file.
        // The file is deleted after each round, so each round makes it again after it was closed.
        using var writer = new FileCreatingPieceWriter(new DiskWriter());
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
    public async Task AWriteToAFileThatCantBeMade_FailsWithTheWritersError() {
        using var writer = new FileCreatingPieceWriter(new DiskWriter());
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
}
