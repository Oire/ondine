using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using MonoTorrent.Connections.TrackerServer;
using MonoTorrent.TrackerServer;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// A real download on loopback, after MonoTorrent's <c>IntegrationTests_RealPieceWriter.cs</c>
/// (https://github.com/alanmcgovern/monotorrent, <c>src/Tests/Tests.MonoTorrent.IntegrationTests/</c>): one
/// <see cref="TorrentService"/> seeds, another downloads, and they find each other through a UDP tracker on
/// 127.0.0.1. Both are bound to 127.0.0.1 with DHT off, each with its own data folder. The leecher is then
/// restarted, to show its totals survive and a finished torrent isn't announced as finished again.
/// </summary>
/// <remarks>
/// It runs on the runner's thread with a 60-second timeout of its own, never inside <c>Gui.Run</c>.
/// </remarks>
public sealed class LoopbackDownloadTests: IAsyncLifetime {
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task ALeecher_DownloadsTheWholeTorrentFromASeeder() {
        using var timeout = new CancellationTokenSource(Timeout);
        var trackerPort = FreeUdpPort();
        using var tracker = new TrackerServer { AllowUnregisteredTorrents = true };
        var listener = TrackerListenerFactory.CreateUdp(IPAddress.Loopback, trackerPort);
        tracker.RegisterListener(listener);
        listener.Start();

        try {
            var torrent = await TestTorrents.CreateWithTrackerAsync(
                _host.Sources,
                "Loopback",
                new Uri($"udp://127.0.0.1:{trackerPort}/announce"),
                ("one.bin", 300_000),
                (Path.Combine("sub", "two.bin"), 70_000)
            );
            const long size = 370_000;
            var seeder = _host.CreateService();
            var leecherStorage = _host.CreateStorage();
            var leecher = _host.CreateService(storage: leecherStorage);
            var finished = new TaskCompletionSource<TorrentInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
            leecher.TorrentFinished += (_, info) => finished.TrySetResult(info);

            (await seeder.AddTorrentFileAsync(torrent.TorrentPath, _host.Sources)).Outcome.Should().Be(AddOutcome.Added);
            await EngineTestHost.WaitForAsync(seeder, torrent.Id, info => info.Status == TorrentStatus.Seeding, Timeout);
            (await leecher.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads)).Outcome.Should().Be(AddOutcome.Added);

            var done = await finished.Task.WaitAsync(timeout.Token);

            done.Id.Should().Be(torrent.Id);
            var leeched = Path.Combine(_host.Downloads, "Loopback");
            foreach (var file in new[] { "one.bin", Path.Combine("sub", "two.bin") }) {
                (await File.ReadAllBytesAsync(Path.Combine(leeched, file), timeout.Token))
                    .Should().Equal(await File.ReadAllBytesAsync(Path.Combine(torrent.DataFolder, file), timeout.Token), file);
                FileAllocation.IsSparse(Path.Combine(leeched, file))
                    .Should().BeFalse($"{file} was preallocated: reserving disk space is on by default");
            }

            var seeding = await EngineTestHost.WaitForAsync(
                leecher, torrent.Id, info => info.Status == TorrentStatus.Seeding, Timeout
            );
            seeding.Progress.Should().Be(1);
            seeding.IsComplete.Should().BeTrue();

            var now = _host.Time.GetUtcNow();
            leecher.EntryOf(torrent.Id)!.CurrentTotals(now).Downloaded.Should().BeGreaterThanOrEqualTo(size);
            seeder.EntryOf(torrent.Id)!.CurrentTotals(now).Uploaded.Should().BeGreaterThanOrEqualTo(size);

            // Anything raised late would come in now.
            await Task.Delay(500, timeout.Token);
            _host.Finished.Should().ContainSingle("only the leecher finished, and only once")
                .Which.Id.Should().Be(torrent.Id);
            _host.Failed.Should().BeEmpty();

            // Quitting keeps what was downloaded in the totals, and the next session seeds without news.
            await _host.ShutDownAsync(leecher);
            leecherStorage.Load().Single().DownloadedBytes.Should().BeGreaterThanOrEqualTo(size);
            var restarted = await _host.RestoreServiceAsync(leecherStorage);
            await EngineTestHost.WaitForAsync(restarted, torrent.Id, info => info.Status == TorrentStatus.Seeding, Timeout);
            restarted.EntryOf(torrent.Id)!.CurrentTotals(_host.Time.GetUtcNow()).Downloaded
                .Should().BeGreaterThanOrEqualTo(size);
            await Task.Delay(500, timeout.Token);
            _host.Finished.Should().ContainSingle("a torrent restored as complete hasn't just finished");
        } finally {
            listener.Stop();
        }
    }

    [Fact]
    public async Task ASkippedFileNextToAWantedOne_IsNotReserved() {
        // The wanted file ends inside the first piece, so that piece's last bytes go into the skipped file: the
        // space check left the skipped file out, so it mustn't be given its full size on disk.
        using var timeout = new CancellationTokenSource(Timeout);
        var trackerPort = FreeUdpPort();
        using var tracker = new TrackerServer { AllowUnregisteredTorrents = true };
        var listener = TrackerListenerFactory.CreateUdp(IPAddress.Loopback, trackerPort);
        tracker.RegisterListener(listener);
        listener.Start();

        try {
            const int skippedSize = 8 * 1024 * 1024;
            var torrent = await TestTorrents.CreateWithTrackerAsync(
                _host.Sources,
                "Partial",
                new Uri($"udp://127.0.0.1:{trackerPort}/announce"),
                ("a-wanted.bin", 10_000),
                ("b-skipped.bin", skippedSize)
            );
            var seeder = _host.CreateService();
            var leecher = _host.CreateService();
            var files = (await leecher.ReadTorrentFileAsync(torrent.TorrentPath)).Files;
            files.Select(file => file.Path).Should().Equal("a-wanted.bin", "b-skipped.bin");

            (await seeder.AddTorrentFileAsync(torrent.TorrentPath, _host.Sources)).Outcome.Should().Be(AddOutcome.Added);
            await EngineTestHost.WaitForAsync(seeder, torrent.Id, info => info.Status == TorrentStatus.Seeding, Timeout);
            var skipped = new HashSet<int> { files[1].Index };
            (await leecher.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads, skipped)).Outcome
                .Should().Be(AddOutcome.Added);

            await EngineTestHost.WaitForAsync(leecher, torrent.Id, info => info.Progress == 1, Timeout);
            await _host.ShutDownAsync(leecher);

            var leeched = Path.Combine(_host.Downloads, "Partial");
            var wanted = Path.Combine(leeched, "a-wanted.bin");
            var original = await File.ReadAllBytesAsync(Path.Combine(torrent.DataFolder, "a-wanted.bin"), timeout.Token);
            (await File.ReadAllBytesAsync(wanted, timeout.Token)).Should().Equal(original);
            FileAllocation.IsSparse(wanted).Should().BeFalse("the wanted file was preallocated");
            var neighbour = Path.Combine(leeched, "b-skipped.bin");
            File.Exists(neighbour).Should().BeTrue("the first piece ends in it");
            FileAllocation.AllocatedSize(neighbour).Should().BeLessThan(skippedSize);
            _host.Failed.Should().BeEmpty();
        } finally {
            listener.Stop();
        }
    }

    private static int FreeUdpPort() {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
}
