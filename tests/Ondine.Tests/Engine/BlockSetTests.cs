using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.Connections.TrackerServer;
using MonoTorrent.TrackerServer;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// The torrents a block stopped, on a real <see cref="TorrentService"/> bound to 127.0.0.1: what the kill switch
/// does to them through <see cref="IEngineControl"/>, and what the user can do to them while blocked and after.
/// </summary>
/// <remarks>
/// These tests drive the engine, so they run on the runner's thread with their own timeouts, never inside
/// <c>Gui.Run</c>.
/// </remarks>
public sealed class BlockSetTests: IAsyncLifetime {
    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task StopForBlock_StopsEveryRunningTorrentAndShowsItBlockedByVpn() {
        var service = _host.CreateService();
        var seeding = await SeedingAsync(service, "Seeding");
        var downloading = await TestTorrents.CreateAsync(_host.Sources, "Downloading", ("d.bin", 20_000));
        await service.AddTorrentFileAsync(downloading.TorrentPath, _host.Downloads);
        var paused = await SeedingAsync(service, "Paused");
        await service.PauseAsync(paused);
        await WaitForAsync(service, downloading.Id, info => info.Status == TorrentStatus.Downloading);

        await service.StopForBlockAsync();

        _host.BindAddress.Mode.Should().Be(BindMode.Blocked);

        foreach (var id in new[] { seeding, downloading.Id }) {
            service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
            service.EntryOf(id)!.PausedByBlock.Should().BeTrue();
            service.GetInfo(id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        }

        service.EntryOf(paused)!.PausedByBlock.Should().BeFalse("the user's pause isn't the block's");
        service.GetInfo(paused)!.Status.Should().Be(TorrentStatus.Paused);
    }

    [Fact]
    public async Task StopForBlock_StillStopsATorrentWhoseFastResumeFileIsBusy() {
        var service = _host.CreateService();
        var busy = await SeedingAsync(service, "Busy");
        var other = await SeedingAsync(service, "Other");

        using (await EngineTestHost.HoldFastResumeFileAsync(service, busy)) {
            await service.StopForBlockAsync();
        }

        foreach (var id in new[] { busy, other }) {
            service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped, id);
            service.GetInfo(id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        }
    }

    [Fact]
    public async Task StopForBlock_StillStopsATorrentThatAFinishingStartRunsAgain() {
        var service = _host.CreateService();
        var undone = await SeedingAsync(service, "Undone");
        var other = await SeedingAsync(service, "Other");
        await EngineTestHost.WaitForFastResumeWriteAsync(service, undone);
        var undoneManager = service.EntryOf(undone)!.Manager;
        var stops = new List<(string Name, BindMode Mode, TorrentState UndoneState)>();
        service.StopManager = EngineTestHost.StopUndoneOnce(manager => {
            lock (stops) {
                stops.Add((manager.Name, _host.BindAddress.Mode, undoneManager.State));
            }
        });

        await service.StopForBlockAsync();

        // The torrents stop in the order they were added, and the undone stop is made again before the next one.
        stops.Select(stop => stop.Name).Should().StartWith(["Undone", "Undone", "Other"]);
        stops[2].UndoneState.Should().Be(TorrentState.Stopped, "the undone stop was made again at once");
        stops.Select(stop => stop.Mode).Should().AllBeEquivalentTo(BindMode.Blocked, "sockets are blocked first");

        foreach (var id in new[] { undone, other }) {
            service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped, id);
            service.GetInfo(id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        }

        await Task.Delay(300, TestContext.Current.CancellationToken);
        service.EntryOf(undone)!.Manager.State.Should().Be(TorrentState.Stopped, "nothing runs it again");
    }

    [Fact]
    public async Task Resume_IsRefusedWhileBlocked() {
        var service = _host.CreateService();
        var id = await SeedingAsync(service, "Refused");
        var paused = await SeedingAsync(service, "UserPaused");
        await service.PauseAsync(paused);
        await service.StopForBlockAsync();

        (await service.ResumeAsync(id)).Should().Be(ResumeResult.BlockedByVpn);
        (await service.ResumeAsync(paused)).Should().Be(ResumeResult.BlockedByVpn);
        (await service.ResumeAllAsync()).Should().Be(ResumeResult.BlockedByVpn);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        service.EntryOf(paused)!.UserPaused.Should().BeTrue("a refused resume changes nothing");
        service.EntryOf(paused)!.Manager.State.Should().Be(TorrentState.Stopped);
    }

    [Fact]
    public async Task Resume_OfATorrentThatIsNotThere_IsNotFound() {
        var service = _host.CreateService();

        (await service.ResumeAsync("0123")).Should().Be(ResumeResult.NotFound);
    }

    [Fact]
    public async Task AManualResumeWhileProtected_TakesTheTorrentOutOfTheBlockSet() {
        var service = _host.CreateService();
        var resumed = await SeedingAsync(service, "Resumed");
        var waiting = await SeedingAsync(service, "Waiting");
        await service.StopForBlockAsync();
        await service.RebindAsync(IPAddress.Loopback, null);

        (await service.ResumeAsync(resumed)).Should().Be(ResumeResult.Resumed);

        await WaitForAsync(service, resumed, info => info.Status == TorrentStatus.Seeding);
        service.EntryOf(resumed)!.PausedByBlock.Should().BeFalse();
        service.GetInfo(waiting)!.Status.Should().Be(TorrentStatus.BlockedByVpn, "only the one the user resumed runs");

        await service.ResumeAfterBlockAsync();

        await WaitForAsync(service, waiting, info => info.Status == TorrentStatus.Seeding);
        service.EntryOf(waiting)!.PausedByBlock.Should().BeFalse();
    }

    [Fact]
    public async Task ResumeAfterBlock_StartsOnlyTheTorrentsTheBlockStopped() {
        var service = _host.CreateService();
        var blocked = await SeedingAsync(service, "Blocked");
        var paused = await SeedingAsync(service, "Paused");
        await service.PauseAsync(paused);
        await service.StopForBlockAsync();
        await service.RebindAsync(IPAddress.Loopback, null);

        await service.ResumeAfterBlockAsync();

        await WaitForAsync(service, blocked, info => info.Status == TorrentStatus.Seeding);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        service.GetInfo(paused)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(paused)!.Manager.State.Should().Be(TorrentState.Stopped);
    }

    [Fact]
    public async Task ResumeAfterBlock_DoesNothingWhileStillBlocked() {
        var service = _host.CreateService();
        var id = await SeedingAsync(service, "Still");
        await service.StopForBlockAsync();

        await service.ResumeAfterBlockAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.EntryOf(id)!.PausedByBlock.Should().BeTrue();
    }

    [Fact]
    public async Task PausingABlockedTorrent_MakesItTheUsersPause() {
        var service = _host.CreateService();
        var id = await SeedingAsync(service, "Mine");
        await service.StopForBlockAsync();

        await service.PauseAsync(id);

        service.EntryOf(id)!.PausedByBlock.Should().BeFalse();
        service.EntryOf(id)!.UserPaused.Should().BeTrue();
        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Paused);

        await service.RebindAsync(IPAddress.Loopback, null);
        await service.ResumeAfterBlockAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped, "it no longer resumes with the block set");
    }

    [Fact]
    public async Task Adding_BeforeTheFirstStart_WaitsInTheBlockSetAndStartsWithTheOthers() {
        var service = _host.CreateService(start: false);
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Early", ("e.bin", 20_000));

        (await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder)).Outcome.Should().Be(AddOutcome.Added);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);

        await service.StartAsync();

        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        service.EntryOf(torrent.Id)!.PausedByBlock.Should().BeFalse();
    }

    [Fact]
    public async Task Adding_WhileBlocked_WaitsInTheBlockSet() {
        var service = _host.CreateService();
        await service.StopForBlockAsync();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Late", ("l.bin", 20_000));

        (await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads)).Outcome.Should().Be(AddOutcome.Added);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);

        await service.RebindAsync(IPAddress.Loopback, null);
        await service.ResumeAfterBlockAsync();

        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.FetchingDetails);
    }

    [Fact]
    public async Task TheBlockSet_SurvivesARestartAsPausedByBlock_AndTheFirstStartResumesIt() {
        var storage = _host.CreateStorage();
        var service = _host.CreateService(storage: storage);
        var blocked = await SeedingAsync(service, "Blocked");
        var paused = await SeedingAsync(service, "Paused");
        await service.PauseAsync(paused);
        await service.StopForBlockAsync();

        var saved = storage.Load();
        saved.Single(torrent => torrent.Id == blocked).PausedByBlock.Should().BeTrue();
        saved.Single(torrent => torrent.Id == blocked).UserPaused.Should().BeFalse();
        saved.Single(torrent => torrent.Id == paused).PausedByBlock.Should().BeFalse();
        await _host.ShutDownAsync(service);

        var restarted = _host.CreateService(storage: storage, start: false);
        await restarted.RestoreAsync();

        restarted.GetInfo(blocked)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        restarted.EntryOf(blocked)!.PausedByBlock.Should().BeTrue();

        await _host.ShutDownAsync(restarted);
        _host.BindAddress.SetBound(IPAddress.Loopback, null);
        var started = await _host.RestoreServiceAsync(storage);

        await WaitForAsync(started, blocked, info => info.Status == TorrentStatus.Seeding);
        started.GetInfo(paused)!.Status.Should().Be(TorrentStatus.Paused, "the first start leaves the user's pauses alone");
        storage.Load().Single(torrent => torrent.Id == blocked).PausedByBlock.Should().BeFalse();
    }

    [Fact]
    public async Task TheFirstStart_LeavesATorrentThatNoLongerFitsStopped() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Grown", ("g.bin", 40_000));
        storage.Save([
            new StoredTorrent {
                Id = torrent.Id, Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
                SaveFolder = _host.Downloads, PausedByBlock = true,
            },
        ]);
        _host.FreeSpace.BytesFree = 1_000;

        var service = await _host.RestoreServiceAsync(storage);

        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.Error);
        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        _host.Failed.Should().ContainSingle().Which.Id.Should().Be(torrent.Id);
    }

    [Fact]
    public async Task Rebind_MovesTheListenerToTheNewAddress() {
        var service = _host.CreateService(EngineTestHost.TestOptions with { Port = EngineTestHost.FreePort() });
        var loopback2 = IPAddress.Parse("127.0.0.2");

        await service.RebindAsync(loopback2, null);

        service.EngineSettings.ListenEndPoints["ipv4"].Address.Should().Be(loopback2);
        _host.BindAddress.For(AddressFamily.InterNetwork).Should().Be(loopback2);
    }

    [Theory]
    [InlineData("0.0.0.0", null)]
    [InlineData("127.0.0.1", "fe80::1")]
    [InlineData(null, "2001:db8::1")]
    public async Task ARebindThatFails_LeavesEverythingBlocked(string? ipv4, string? ipv6) {
        var service = _host.CreateService(EngineTestHost.TestOptions with { Port = EngineTestHost.FreePort() });

        var rebind = () => service.RebindAsync(
            ipv4 is null ? null : IPAddress.Parse(ipv4),
            ipv6 is null ? null : IPAddress.Parse(ipv6)
        );

        await rebind.Should().ThrowAsync<ArgumentException>();
        _host.BindAddress.Mode.Should().Be(BindMode.Blocked);
        service.EngineSettings.ListenEndPoints.Should().BeEmpty();
    }

    [Fact]
    public async Task StopForBlock_SendsNoStoppedAnnounce_ThoughAUserPauseDoes() {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var trackerPort = FreeUdpPort();
        using var tracker = new TrackerServer { AllowUnregisteredTorrents = true };
        var listener = TrackerListenerFactory.CreateUdp(IPAddress.Loopback, trackerPort);
        var announces = new ConcurrentQueue<(string Id, TorrentEvent Event)>();
        listener.AnnounceReceived += (_, request) =>
            announces.Enqueue((request.InfoHash?.ToHex().ToLowerInvariant() ?? "", request.Event));
        tracker.RegisterListener(listener);
        listener.Start();

        try {
            var announce = new Uri($"udp://127.0.0.1:{trackerPort}/announce");
            var service = _host.CreateService();
            var paused = await SeedingWithTrackerAsync(service, "PausedAnnounces", announce);
            var blocked = await SeedingWithTrackerAsync(service, "BlockedIsSilent", announce);
            await WaitUntilAsync(() => announces.Contains((paused, TorrentEvent.Started)), timeout.Token);
            await WaitUntilAsync(() => announces.Contains((blocked, TorrentEvent.Started)), timeout.Token);

            await service.PauseAsync(paused);
            await WaitUntilAsync(() => announces.Contains((paused, TorrentEvent.Stopped)), timeout.Token);

            await service.StopForBlockAsync();
            await Task.Delay(1000, timeout.Token);

            service.EntryOf(blocked)!.Manager.State.Should().Be(TorrentState.Stopped);
            announces.Where(item => item.Id == blocked).Select(item => item.Event)
                .Should().Equal([TorrentEvent.Started], "nothing leaves once the block began, not even the stop's announce");
        } finally {
            listener.Stop();
        }
    }

    /// <summary>Adds a complete torrent and waits until it seeds.</summary>
    private async Task<string> SeedingAsync(TorrentService service, string name) {
        var torrent = await TestTorrents.CreateAsync(_host.Sources, name, (name + ".bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        return torrent.Id;
    }

    private async Task<string> SeedingWithTrackerAsync(TorrentService service, string name, Uri announce) {
        var torrent = await TestTorrents.CreateWithTrackerAsync(_host.Sources, name, announce, (name + ".bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        return torrent.Id;
    }

    private static Task<TorrentInfo> WaitForAsync(TorrentService service, string id, Func<TorrentInfo, bool> condition) =>
        EngineTestHost.WaitForAsync(service, id, condition);

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken token) {
        while (!condition()) {
            await Task.Delay(20, token);
        }
    }

    private static int FreeUdpPort() {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }
}
