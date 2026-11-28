using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using MonoTorrent;
using MonoTorrent.Connections.TrackerServer;
using MonoTorrent.Trackers;
using MonoTorrent.TrackerServer;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// The Details dialog's records: how <see cref="DetailsMapper"/> words MonoTorrent's view of a torrent, and what
/// <see cref="TorrentService.GetDetailsAsync"/> and <see cref="TorrentService.GetPeersAsync"/> give for real
/// torrents on an engine bound to 127.0.0.1.
/// </summary>
/// <remarks>
/// The tests that drive the engine run on the runner's thread with their own timeouts, never inside
/// <c>Gui.Run</c>.
/// </remarks>
public sealed class TorrentDetailsTests: IAsyncLifetime {
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task ATorrentWithNoTrackersAndNoPeers_HasItsGeneralFactsAndItsFiles() {
        var service = _host.CreateService();
        var torrent = await TestTorrents.CreateWithAsync(
            _host.Sources,
            "Series",
            null,
            "Season one, with extras",
            (Path.Combine("Season 1", "Extras", "Interview.mkv"), 30_000),
            (Path.Combine("Season 1", "Episode.mkv"), 50_000),
            ("readme.txt", 1_000)
        );
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);

        var details = await service.GetDetailsAsync(torrent.Id);

        details.Should().NotBeNull();
        details!.Id.Should().Be(torrent.Id);
        details.Name.Should().Be("Series");
        details.SavePath.Should().Be(Path.GetFullPath(_host.Downloads));
        details.Size.Should().Be(81_000);
        details.Added.Should().Be(_host.Time.GetUtcNow());
        details.InfoHash.Should().Be(torrent.Id);
        details.Comment.Should().Be("Season one, with extras");
        details.HasMetadata.Should().BeTrue();
        details.Trackers.Should().BeEmpty();
        details.Files.Select(static file => file.Path).Should().Equal(
            "readme.txt",
            Path.Combine("Season 1", "Episode.mkv"),
            Path.Combine("Season 1", "Extras", "Interview.mkv")
        );
        details.Files.Select(static file => file.Size).Should().Equal(1_000, 50_000, 30_000);
        details.Files.Should().OnlyContain(static file => file.Progress == 0 && !file.IsSkipped);

        (await service.GetPeersAsync(torrent.Id)).Should().BeEmpty("nothing else runs a torrent here");
    }

    [Fact]
    public async Task ASkippedFile_IsMarked_AndLeftOutOfTheSize() {
        var service = _host.CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Pair", ("big.bin", 40_000), ("small.bin", 2_000));
        var read = await service.ReadTorrentFileAsync(torrent.TorrentPath);
        var small = read.Files.Single(static file => file.Path.EndsWith("small.bin", StringComparison.Ordinal));

        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads, new HashSet<int> { small.Index });
        var details = await service.GetDetailsAsync(torrent.Id);

        details!.Size.Should().Be(40_000);
        details.Files.Single(static file => file.Path.EndsWith("small.bin", StringComparison.Ordinal))
            .IsSkipped.Should().BeTrue();
        details.Files.Single(static file => file.Path.EndsWith("big.bin", StringComparison.Ordinal))
            .IsSkipped.Should().BeFalse();
    }

    [Fact]
    public async Task ACompleteTorrent_HasEveryFileDone() {
        var service = _host.CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Done", ("a.bin", 20_000), ("b.bin", 0));

        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await EngineTestHost.WaitForAsync(service, torrent.Id, static info => info.Status == TorrentStatus.Seeding);
        var details = await service.GetDetailsAsync(torrent.Id);

        details!.Files.Should().HaveCount(2).And.OnlyContain(static file => file.Progress == 1);
    }

    [Fact]
    public async Task AMagnetLinkWithoutDetails_HasNoFilesYet() {
        var service = _host.CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Magnetic", ("m.bin", 20_000));

        await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads);
        var details = await service.GetDetailsAsync(torrent.Id);

        details!.Name.Should().Be("Magnetic");
        details.HasMetadata.Should().BeFalse();
        details.Size.Should().Be(0);
        details.Files.Should().BeEmpty();
        details.Comment.Should().BeEmpty();
        details.Trackers.Should().BeEmpty();
    }

    [Fact]
    public async Task ATrackerOfTheTorrent_IsListedWithItsStatus() {
        var service = _host.CreateService();
        var announce = new Uri($"udp://127.0.0.1:{FreeUdpPort()}/announce");
        var torrent = await TestTorrents.CreateWithTrackerAsync(_host.Sources, "Tracked", announce, ("t.bin", 20_000));

        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
        var details = await service.GetDetailsAsync(torrent.Id);

        var tracker = details!.Trackers.Should().ContainSingle().Subject;
        tracker.Url.Should().Be(announce.OriginalString);
        Enum.IsDefined(tracker.Status).Should().BeTrue();
    }

    [Fact]
    public async Task AnUnknownTorrent_HasNoDetailsAndNoPeers() {
        var service = _host.CreateService();

        (await service.GetDetailsAsync("0123456789abcdef0123456789abcdef01234567")).Should().BeNull();
        (await service.GetPeersAsync("0123456789abcdef0123456789abcdef01234567")).Should().BeEmpty();
    }

    [Fact]
    public async Task ASeederAndALeecher_SeeEachOtherAsPeers() {
        using var timeout = new CancellationTokenSource(Timeout);
        var trackerPort = FreeUdpPort();
        using var tracker = new TrackerServer { AllowUnregisteredTorrents = true };
        var listener = TrackerListenerFactory.CreateUdp(IPAddress.Loopback, trackerPort);
        tracker.RegisterListener(listener);
        listener.Start();

        try {
            var torrent = await TestTorrents.CreateWithTrackerAsync(
                _host.Sources,
                "Swarm",
                new Uri($"udp://127.0.0.1:{trackerPort}/announce"),
                ("swarm.bin", 4 * 1024 * 1024)
            );

            // Slow enough that the leecher is still downloading, and connected, while the peers are read.
            var seeder = _host.CreateService(EngineTestHost.TestOptions with { MaximumUploadRate = 16 * 1024 });
            var leecher = _host.CreateService();
            await seeder.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
            await EngineTestHost.WaitForAsync(seeder, torrent.Id, static info => info.Status == TorrentStatus.Seeding,
                Timeout);
            await leecher.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);

            var fromSeeder = await WaitForPeerAsync(seeder, torrent.Id, static _ => true, timeout.Token);
            var fromLeecher = await WaitForPeerAsync(leecher, torrent.Id, static peer => peer.IsSeed, timeout.Token);

            fromSeeder.Address.Should().StartWith("127.0.0.1:");
            fromLeecher.Address.Should().StartWith("127.0.0.1:");
            fromSeeder.Client.Should().Be("MonoTorrent");
            fromLeecher.Client.Should().Be("MonoTorrent");
            fromSeeder.Direction.Should().NotBe(fromLeecher.Direction, "one of them opened the connection");
            fromLeecher.IsSeed.Should().BeTrue();
            fromLeecher.Progress.Should().Be(1);
            fromSeeder.IsSeed.Should().BeFalse();
            fromSeeder.Progress.Should().BeLessThan(1);
        } finally {
            listener.Stop();
        }
    }

    [Fact]
    public void NoTrackersAndNoPeers_MapToEmptyLists() {
        DetailsMapper.Trackers([]).Should().BeEmpty();
        DetailsMapper.Peers([]).Should().BeEmpty();
        DetailsMapper.Files([]).Should().BeEmpty();
    }

    [Fact]
    public void Files_AreSortedByPath_WithEachFolderTogether() {
        using var culture = new CultureScope("en-US");
        FileDetails[] files = [
            new(@"Season 2\Episode.mkv", 1, 0),
            new(@"season 1\Extras\Interview.mkv", 1, 0),
            new(@"Season 1 Trailer.mkv", 1, 0),
            new(@"Season 1\Episode.mkv", 1, 0),
            new("Cover.jpg", 1, 0),
        ];

        DetailsMapper.Sorted(files).Select(static file => file.Path).Should().Equal(
            "Cover.jpg",
            @"Season 1\Episode.mkv",
            @"season 1\Extras\Interview.mkv",
            "Season 1 Trailer.mkv",
            @"Season 2\Episode.mkv"
        );
    }

    [Fact]
    public void FilePathComparer_PutsAFolderBeforeItsOwnFiles_AndTakesEitherSeparator() {
        var comparer = FilePathComparer.Instance;

        comparer.Compare("A", @"A\b.txt").Should().BeNegative();
        comparer.Compare(@"A\b.txt", "A/b.txt").Should().NotBe(0, "the order stays fixed");
        comparer.Compare(@"A\b.txt", "A/c.txt").Should().BeNegative();
        comparer.Compare(null, "a").Should().BeNegative();
        comparer.Compare("a", null).Should().BePositive();
        comparer.Compare("a", "a").Should().Be(0);
    }

    [Theory]
    [InlineData("ipv4://203.0.113.5:51413/", "203.0.113.5:51413")]
    [InlineData("ipv6://[2001:db8::1]:6881/", "[2001:db8::1]:6881")]
    [InlineData("http://seed.example.org/files/", "http://seed.example.org/files/")]
    public void Address_IsTheAddressAndPort_OrAWebSeedsAddress(string uri, string expected) =>
        DetailsMapper.Address(new Uri(uri)).Should().Be(expected);

    [Fact]
    public void ClientName_IsTheProgram_OrTheShortIdWhenItsUnknown() {
        DetailsMapper.ClientName(ClientApp.qBittorrent, "qB4650").Should().Be("qBittorrent");
        DetailsMapper.ClientName(ClientApp.Unknown, " XY1234 ").Should().Be("XY1234");
        DetailsMapper.ClientName(ClientApp.Unknown, null).Should().BeEmpty();
    }

    [Theory]
    [InlineData(TrackerState.Unknown, nameof(TrackerStatus.NotContacted))]
    [InlineData(TrackerState.Connecting, nameof(TrackerStatus.Connecting))]
    [InlineData(TrackerState.Ok, nameof(TrackerStatus.Working))]
    [InlineData(TrackerState.Offline, nameof(TrackerStatus.Offline))]
    [InlineData(TrackerState.InvalidResponse, nameof(TrackerStatus.InvalidResponse))]
    public void EveryTrackerState_HasOndinesWord(TrackerState state, string expected) =>
        DetailsMapper.StatusOf(state).Should().Be(Enum.Parse<TrackerStatus>(expected));

    [Fact]
    public void TheTrackersMessage_IsItsFailureFirst_ThenItsWarning() {
        DetailsMapper.MessageOf(" Torrent not registered ", "Slow down").Should().Be("Torrent not registered");
        DetailsMapper.MessageOf("", "Slow down").Should().Be("Slow down");
        DetailsMapper.MessageOf(null, " ").Should().BeNull();
    }

    [Theory]
    [InlineData(0, 0, 1)]
    [InlineData(500, 1000, 0.5)]
    [InlineData(2000, 1000, 1)]
    [InlineData(-5, 1000, 0)]
    public void AFilesProgress_IsWhatsDownloaded_AndAnEmptyFileIsDone(long downloaded, long length, double expected) =>
        DetailsMapper.Progress(downloaded, length).Should().Be(expected);

    [Theory]
    [InlineData(50.0, 0.5)]
    [InlineData(100.0, 1)]
    [InlineData(Double.NaN, 0)]
    [InlineData(150.0, 1)]
    public void APeersProgress_IsItsShareOfThePieces(double percent, double expected) =>
        DetailsMapper.PeerProgress(percent).Should().Be(expected);

    // A peer is listed as soon as it connects, before its bitfield arrives, so the caller says what it waits for.
    private static async Task<PeerDetails> WaitForPeerAsync(TorrentService service, string id,
        Func<PeerDetails, bool> ready, CancellationToken cancellation) {
        while (true) {
            if (await service.GetPeersAsync(id) is [var peer, ..] && ready(peer)) {
                return peer;
            }

            await Task.Delay(50, cancellation);
        }
    }

    private static int FreeUdpPort() {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
}
