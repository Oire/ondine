using AwesomeAssertions;
using MonoTorrent.Client;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// <see cref="SeedingGoal"/> on its own, and <see cref="TorrentService"/> enforcing it on the cumulative totals
/// of a complete torrent restored with stored totals. The clock is a fake, so seeding time moves only when a
/// test moves it.
/// </summary>
public sealed class SeedingGoalTests: IAsyncLifetime {
    private const int Size = 40_000;

    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public void TheDefault_IsNever_WithTwoAndTwentyFourHoursKept() {
        var goal = new SeedingGoal();

        goal.Should().Be(SeedingGoal.Never);
        goal.Kind.Should().Be(SeedingGoalKind.Never);
        goal.Ratio.Should().Be(2.0);
        goal.SeedingTime.Should().Be(TimeSpan.FromHours(24));
    }

    [Fact]
    public void Never_IsNeverReached() =>
        SeedingGoal.Never.IsReachedBy(1_000_000, TimeSpan.FromDays(3_650)).Should().BeFalse();

    [Theory]
    [InlineData(1.99, false)]
    [InlineData(2.0, true)]
    [InlineData(2.01, true)]
    public void Ratio_IsReachedAtTheRatio(double ratio, bool reached) =>
        SeedingGoal.AtRatio(2.0).IsReachedBy(ratio, TimeSpan.Zero).Should().Be(reached);

    [Fact]
    public void Ratio_IgnoresTheSeedingTime() =>
        SeedingGoal.AtRatio(2.0).IsReachedBy(0.5, TimeSpan.FromDays(365)).Should().BeFalse();

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void SeedingTime_IsReachedAfterTheTime(int secondsFromGoal, bool reached) {
        var goal = SeedingGoal.After(TimeSpan.FromHours(24));

        goal.IsReachedBy(0, TimeSpan.FromHours(24) + TimeSpan.FromSeconds(secondsFromGoal)).Should().Be(reached);
    }

    [Fact]
    public void SeedingTime_IgnoresTheRatio() =>
        SeedingGoal.After(TimeSpan.FromHours(1)).IsReachedBy(100, TimeSpan.FromMinutes(59)).Should().BeFalse();

    [Fact]
    public async Task ARatioGoal_StopsATorrentThatReachesIt_AndResumingSeedsAgain() {
        // 80,000 up for 40,000 down: a ratio of 2 from earlier sessions.
        var (service, storage, id) = await RestoreSeedingAsync(uploaded: 2 * Size, downloaded: Size, seedingSeconds: 0);

        service.SetSeedingGoal(SeedingGoal.AtRatio(2.5));
        await service.CheckSeedingGoalsAsync();
        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Seeding, "a ratio of 2 hasn't reached 2.5");

        service.SetSeedingGoal(SeedingGoal.AtRatio(2.0));
        await service.CheckSeedingGoalsAsync();

        var stopped = service.GetInfo(id)!;
        stopped.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(id)!.UserPaused.Should().BeTrue();
        service.EntryOf(id)!.Manager.State.Should().Be(TorrentState.Stopped);
        storage.Load().Single().UserPaused.Should().BeTrue("it stays stopped after a restart");

        await service.ResumeAsync(id);
        await EngineTestHost.WaitForAsync(service, id, info => info.Status == TorrentStatus.Seeding);
        await service.CheckSeedingGoalsAsync();

        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Seeding, "the user asked it to seed on");
        service.EntryOf(id)!.UserPaused.Should().BeFalse();
        storage.Load().Single().ResumedPastGoal.Should().BeTrue();
    }

    [Fact]
    public async Task ARatioGoal_CountsTheTotalsOfEarlierSessions() {
        // Nothing was uploaded this session; the stored totals alone reach the goal.
        var (service, _, id) = await RestoreSeedingAsync(uploaded: 3 * Size, downloaded: Size, seedingSeconds: 0);
        service.SetSeedingGoal(SeedingGoal.AtRatio(3.0));

        await service.CheckSeedingGoalsAsync();

        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Paused);
    }

    [Fact]
    public async Task ASeedingTimeGoal_StopsATorrentOnceItHasSeededLongEnough() {
        var almost = (long)(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1)).TotalSeconds;
        var (service, storage, id) = await RestoreSeedingAsync(uploaded: 0, downloaded: Size, seedingSeconds: almost);
        service.SetSeedingGoal(SeedingGoal.After(TimeSpan.FromHours(24)));

        await service.CheckSeedingGoalsAsync();
        _host.Time.Advance(TimeSpan.FromSeconds(59));
        await service.CheckSeedingGoalsAsync();
        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Seeding, "23 hours, 59 minutes and 59 seconds isn't 24 hours");

        _host.Time.Advance(TimeSpan.FromSeconds(1));
        await service.CheckSeedingGoalsAsync();

        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(id)!.UserPaused.Should().BeTrue();
        storage.Load().Single().SeedingSeconds.Should().Be((long)TimeSpan.FromHours(24).TotalSeconds);
    }

    [Fact]
    public async Task AGoalStop_StillStops_WhenTheFastResumeFileIsBusy() {
        // MonoTorrent writes this file without waiting as a torrent starts seeding, so a stop that comes at once
        // can find it in use. Holding it open makes that happen every time.
        var (service, storage, id) = await RestoreSeedingAsync(uploaded: 3 * Size, downloaded: Size, seedingSeconds: 0);
        service.SetSeedingGoal(SeedingGoal.AtRatio(3.0));

        using (await EngineTestHost.HoldFastResumeFileAsync(service, id)) {
            await service.CheckSeedingGoalsAsync();
        }

        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(id)!.UserPaused.Should().BeTrue();
        storage.Load().Single().UserPaused.Should().BeTrue("the list is still saved");
    }

    [Fact]
    public async Task Never_LeavesEvenAHighRatioSeeding() {
        var (service, _, id) = await RestoreSeedingAsync(uploaded: 100 * Size, downloaded: Size, seedingSeconds: 10_000_000);
        service.SeedingGoal.Should().Be(SeedingGoal.Never, "Never is the default");

        await service.CheckSeedingGoalsAsync();

        service.GetInfo(id)!.Status.Should().Be(TorrentStatus.Seeding);
    }

    [Fact]
    public async Task ATorrentStillDownloading_IsNotStoppedByTheGoal() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Unfinished", ("u.bin", Size));
        storage.Save([
            new StoredTorrent {
                Id = torrent.Id, Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
                SaveFolder = _host.Downloads, UploadedBytes = 10 * Size, DownloadedBytes = 1,
            },
        ]);
        var service = _host.CreateService(storage: storage);
        await service.RestoreAsync();
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);
        service.SetSeedingGoal(SeedingGoal.AtRatio(1.0));

        await service.CheckSeedingGoalsAsync();

        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.Downloading);
    }

    /// <summary>A complete torrent restored with stored totals, once it seeds.</summary>
    private async Task<(TorrentService Service, TorrentStorageService Storage, string Id)> RestoreSeedingAsync(
        long uploaded,
        long downloaded,
        long seedingSeconds
    ) {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Seeded", ("s.bin", Size));
        storage.Save([
            new StoredTorrent {
                Id = torrent.Id,
                Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
                SaveFolder = torrent.SeedFolder,
                UploadedBytes = uploaded,
                DownloadedBytes = downloaded,
                SeedingSeconds = seedingSeconds,
            },
        ]);
        var service = _host.CreateService(storage: storage);
        await service.RestoreAsync();
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        return (service, storage, torrent.Id);
    }
}
