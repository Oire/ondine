using System.Net;
using AwesomeAssertions;
using MonoTorrent.Client;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// The active-torrent limits on a real <see cref="TorrentService"/> bound to 127.0.0.1: the planner's decisions
/// carried out, queued torrents shown as Queued, and a queued torrent started as soon as a slot frees up.
/// </summary>
/// <remarks>
/// These tests drive the engine, so they run on the runner's thread with their own timeouts, never inside
/// <c>Gui.Run</c>. The downloads have no peers, so they stay Downloading.
/// </remarks>
public sealed class TorrentQueueTests: IAsyncLifetime {
    private static readonly RunLimits OneDownload = new() { MaximumActiveDownloads = 1 };

    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task WithoutLimits_EveryTorrentRuns() {
        var service = _host.CreateService();

        var ids = new List<string>();

        for (var i = 0; i < 3; i++) {
            ids.Add(await AddDownloadAsync(service, "Free" + i));
        }

        foreach (var id in ids) {
            await WaitForAsync(service, id, info => info.Status == TorrentStatus.Downloading);
        }
    }

    [Fact]
    public async Task ADownloadLimit_QueuesTheRest_AndAPauseStartsTheNextOne() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(new RunLimits { MaximumActiveDownloads = 2 });
        var first = await AddDownloadAsync(service, "First");
        var second = await AddDownloadAsync(service, "Second");
        var third = await AddDownloadAsync(service, "Third");

        await WaitForAsync(service, first, info => info.Status == TorrentStatus.Downloading);
        await WaitForAsync(service, second, info => info.Status == TorrentStatus.Downloading);
        service.GetInfo(third)!.Status.Should().Be(TorrentStatus.Queued);
        service.EntryOf(third)!.Manager.State.Should().Be(TorrentState.Stopped);

        await service.PauseAsync(first);

        await WaitForAsync(service, third, info => info.Status == TorrentStatus.Downloading);
        service.GetInfo(first)!.Status.Should().Be(TorrentStatus.Paused);
    }

    [Fact]
    public async Task ResumingAQueuedTorrent_StartsIt_AndQueuesTheLastStartedOne() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(new RunLimits { MaximumActiveDownloads = 2 });
        var first = await AddDownloadAsync(service, "First");
        var second = await AddDownloadAsync(service, "Second");
        var third = await AddDownloadAsync(service, "Third");
        await WaitForAsync(service, second, info => info.Status == TorrentStatus.Downloading);

        (await service.ResumeAsync(third)).Should().Be(ResumeResult.Resumed);

        await WaitForAsync(service, third, info => info.Status == TorrentStatus.Downloading);
        service.GetInfo(first)!.Status.Should().Be(TorrentStatus.Downloading);
        service.GetInfo(second)!.Status.Should().Be(TorrentStatus.Queued);
        service.EntryOf(second)!.Manager.State.Should().Be(TorrentState.Stopped);
    }

    [Fact]
    public async Task RemovingARunningTorrent_StartsAQueuedOne() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(OneDownload);
        var first = await AddDownloadAsync(service, "First");
        var second = await AddDownloadAsync(service, "Second");
        await WaitForAsync(service, first, info => info.Status == TorrentStatus.Downloading);
        service.GetInfo(second)!.Status.Should().Be(TorrentStatus.Queued);

        await service.RemoveAsync(first, deleteFiles: true);

        await WaitForAsync(service, second, info => info.Status == TorrentStatus.Downloading);
    }

    [Fact]
    public async Task NewLimits_ApplyAtOnce() {
        var service = _host.CreateService();
        var first = await AddDownloadAsync(service, "First");
        var second = await AddDownloadAsync(service, "Second");
        await WaitForAsync(service, second, info => info.Status == TorrentStatus.Downloading);

        await service.SetRunLimitsAsync(OneDownload);

        service.RunLimits.Should().Be(OneDownload);
        service.GetInfo(second)!.Status.Should().Be(TorrentStatus.Queued);
        service.EntryOf(second)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(first)!.Status.Should().Be(TorrentStatus.Downloading);

        await service.SetRunLimitsAsync(RunLimits.None);

        await WaitForAsync(service, second, info => info.Status == TorrentStatus.Downloading);
    }

    [Fact]
    public async Task ASeedLimit_QueuesTheLaterSeeds() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(new RunLimits { MaximumActiveSeeds = 1 });
        var first = await AddSeedAsync(service, "FirstSeed");
        await WaitForAsync(service, first, info => info.Status == TorrentStatus.Seeding);

        var second = await AddSeedAsync(service, "SecondSeed");

        // It's checked first, as a download would be, and queued once the check finds it complete.
        await WaitForAsync(service, second, info => info.Status == TorrentStatus.Queued);
        service.EntryOf(second)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(first)!.Status.Should().Be(TorrentStatus.Seeding);

        await service.PauseAsync(first);

        await WaitForAsync(service, second, info => info.Status == TorrentStatus.Seeding);
    }

    [Fact]
    public async Task ATorrentFoundComplete_LeavesTheDownloadGroup_AndTheQueuedDownloadStarts() {
        var service = _host.CreateService(start: false);
        await service.SetRunLimitsAsync(OneDownload);
        var seed = await AddSeedAsync(service, "FoundComplete");
        var download = await AddDownloadAsync(service, "Waiting");

        await service.StartAsync();

        // Before its check, the complete torrent counts as a download and takes the only slot.
        await WaitForAsync(service, seed, info => info.Status == TorrentStatus.Seeding);
        await WaitForAsync(service, download, info => info.Status == TorrentStatus.Downloading);
    }

    [Fact]
    public async Task AHeldTorrent_DoesNotTakeASlot() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(OneDownload);
        var paused = await AddDownloadAsync(service, "Paused");
        await service.PauseAsync(paused);

        var running = await AddDownloadAsync(service, "Running");

        await WaitForAsync(service, running, info => info.Status == TorrentStatus.Downloading);
        service.GetInfo(paused)!.Status.Should().Be(TorrentStatus.Paused);
    }

    [Fact]
    public async Task ABlock_PutsQueuedTorrentsInTheBlockSetToo_SoNothingStartsByItselfAfterward() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(OneDownload);
        var first = await AddDownloadAsync(service, "First");
        var queued = await AddDownloadAsync(service, "Queued");
        await WaitForAsync(service, first, info => info.Status == TorrentStatus.Downloading);

        await service.StopForBlockAsync();

        service.EntryOf(queued)!.PausedByBlock.Should().BeTrue();
        service.GetInfo(queued)!.Status.Should().Be(TorrentStatus.BlockedByVpn);

        // Protected again without automatic resume: freeing every slot starts nothing.
        await service.RebindAsync(IPAddress.Loopback, null);
        await service.PauseAsync(first);
        await service.SetRunLimitsAsync(RunLimits.None);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(queued)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(queued)!.Status.Should().Be(TorrentStatus.BlockedByVpn);

        await service.ResumeAfterBlockAsync();

        await WaitForAsync(service, queued, info => info.Status == TorrentStatus.Downloading);
    }

    [Fact]
    public async Task WhileBlocked_FreeingASlotStartsNothing() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(OneDownload);
        var first = await AddDownloadAsync(service, "First");
        var second = await AddDownloadAsync(service, "Second");
        await WaitForAsync(service, first, info => info.Status == TorrentStatus.Downloading);
        await service.StopForBlockAsync();

        await service.RemoveAsync(first, deleteFiles: true);
        await service.SetRunLimitsAsync(RunLimits.None);
        await service.ReplanAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(second)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(second)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
    }

    [Fact]
    public async Task BeforeTheFirstStart_TheLimitsStartNothing() {
        var service = _host.CreateService(start: false);
        var id = await AddDownloadAsync(service, "Early");

        await service.SetRunLimitsAsync(new RunLimits { MaximumActiveDownloads = 5 });
        await service.ReplanAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
    }

    [Fact]
    public async Task AQueuedTorrentThatNoLongerFits_IsHeldWithTheError_AndTheNextOneStarts() {
        var service = _host.CreateService();
        await service.SetRunLimitsAsync(OneDownload);
        var first = await AddDownloadAsync(service, "First", 20_000);
        var big = await AddDownloadAsync(service, "Big", 200_000);
        var small = await AddDownloadAsync(service, "Small", 20_000);
        await WaitForAsync(service, first, info => info.Status == TorrentStatus.Downloading);
        _host.FreeSpace.BytesFree = 100_000;

        await service.PauseAsync(first);

        await WaitForAsync(service, small, info => info.Status == TorrentStatus.Downloading);
        service.GetInfo(big)!.Status.Should().Be(TorrentStatus.Error);
        service.EntryOf(big)!.Holds.Should().Be(TorrentHolds.NoSpace);
        _host.Failed.Should().ContainSingle().Which.Id.Should().Be(big);
    }

    /// <summary>Adds a torrent whose data isn't there and that has no peers, so it stays Downloading.</summary>
    private async Task<string> AddDownloadAsync(TorrentService service, string name, int size = 20_000) {
        var torrent = await TestTorrents.CreateAsync(_host.Sources, name, (name + ".bin", size));
        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, Path.Combine(_host.Downloads, name));
        result.Outcome.Should().Be(AddOutcome.Added);
        return torrent.Id;
    }

    /// <summary>Adds a torrent whose data is complete, so it seeds once checked.</summary>
    private async Task<string> AddSeedAsync(TorrentService service, string name) {
        var torrent = await TestTorrents.CreateAsync(_host.Sources, name, (name + ".bin", 20_000));
        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        result.Outcome.Should().Be(AddOutcome.Added);
        return torrent.Id;
    }

    private static Task<TorrentInfo> WaitForAsync(TorrentService service, string id, Func<TorrentInfo, bool> condition) =>
        EngineTestHost.WaitForAsync(service, id, condition);
}
