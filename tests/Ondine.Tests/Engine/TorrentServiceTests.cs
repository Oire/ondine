using System.Net;
using AwesomeAssertions;
using MonoTorrent;
using MonoTorrent.Client;
using Oire.Ondine.Engine;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// <see cref="TorrentService"/> over a real engine bound to 127.0.0.1, with DHT off and torrents that have
/// no trackers, so nothing leaves the machine. Free disk space comes from a fake.
/// </summary>
/// <remarks>
/// These tests drive the engine, so they run on the runner's thread with their own timeouts, never inside
/// <c>Gui.Run</c>.
/// </remarks>
public sealed class TorrentServiceTests: IAsyncLifetime {
    private const long Plenty = EngineTestHost.Plenty;
    private static readonly EngineOptions TestOptions = EngineTestHost.TestOptions;

    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task AddTorrentFile_AddsStartsAndListsIt() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Alpha", ("alpha.bin", 40_000));

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);

        result.Outcome.Should().Be(AddOutcome.Added);
        result.Id.Should().Be(torrent.Id);
        result.Name.Should().Be("Alpha");
        var info = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);
        info.Name.Should().Be("Alpha");
        info.Size.Should().Be(40_000);
        info.SavePath.Should().Be(Path.GetFullPath(_host.Downloads));
        info.IsComplete.Should().BeFalse();
        info.TimeLeft.Should().BeNull("nothing is downloading, so the time left is unknown");
        info.ErrorText.Should().BeNull();
        _host.Added.Select(added => added.Id).Should().Equal(torrent.Id);
    }

    [Fact]
    public async Task AddMagnet_AddsItWhileItsDetailsAreUnknown() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Magnetic", ("m.bin", 20_000));

        var result = await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads);

        result.Outcome.Should().Be(AddOutcome.Added);
        result.Id.Should().Be(torrent.Id);
        var info = service.GetSnapshot().Should().ContainSingle().Subject;
        info.Name.Should().Be("Magnetic", "the magnet link's display name stands in until the details arrive");
        info.Status.Should().Be(TorrentStatus.FetchingDetails);
        info.Size.Should().Be(0);
        info.TimeLeft.Should().BeNull();
    }

    [Fact]
    public async Task Duplicates_AreFoundByInfoHash() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Twice", ("t.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);

        var file = await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
        var magnet = await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads);

        file.Outcome.Should().Be(AddOutcome.AlreadyPresent);
        file.Id.Should().Be(torrent.Id);
        file.Name.Should().Be("Twice");
        magnet.Outcome.Should().Be(AddOutcome.AlreadyPresent, "a magnet link to a torrent already in the list is a duplicate");
        service.GetSnapshot().Should().ContainSingle();
        _host.Added.Should().ContainSingle();
    }

    [Fact]
    public async Task DuplicateMagnet_IsAlreadyPresent() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "MagnetTwice", ("m.bin", 20_000));
        await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads);

        var again = await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads);

        again.Outcome.Should().Be(AddOutcome.AlreadyPresent);
        again.Id.Should().Be(torrent.Id);
    }

    [Fact]
    public async Task GetSnapshot_IsInAddedOrder() {
        var service = CreateService();
        var ids = new List<string>();

        foreach (var name in new[] { "Charlie", "Alpha", "Bravo" }) {
            var torrent = await TestTorrents.CreateAsync(_host.Sources, name, ("f.bin", 20_000));
            await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
            ids.Add(torrent.Id);
        }

        service.GetSnapshot().Select(info => info.Id).Should().Equal(ids);
    }

    [Fact]
    public async Task ReadTorrentFile_ListsTheFilesAndAddsNothing() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(
            _host.Sources, "Season", ("Episode 1.mkv", 30_000), (Path.Combine("Extras", "Interview.mkv"), 10_000)
        );

        var info = await service.ReadTorrentFileAsync(torrent.TorrentPath);

        info.IsValid.Should().BeTrue();
        info.Name.Should().Be("Season");
        info.InfoHash.Should().Be(torrent.Id);
        info.Files.Select(file => (file.Path, file.Size)).Should().BeEquivalentTo(
            [("Episode 1.mkv", 30_000L), (Path.Combine("Extras", "Interview.mkv"), 10_000L)]
        );
        info.Files.Select(file => file.Index).Should().Equal(Enumerable.Range(0, info.Files.Count));
        service.GetSnapshot().Should().BeEmpty();
        _host.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadTorrentFile_ABrokenOrMissingFile_GivesAReason() {
        var service = CreateService();
        var broken = Path.Combine(_host.Sources, "broken.torrent");
        await File.WriteAllTextAsync(broken, "this is not bencoded", TestContext.Current.CancellationToken);

        var brokenInfo = await service.ReadTorrentFileAsync(broken);
        var missingInfo = await service.ReadTorrentFileAsync(Path.Combine(_host.Sources, "missing.torrent"));

        brokenInfo.IsValid.Should().BeFalse();
        brokenInfo.Reason.Should().Be("broken.torrent isn't a valid torrent file.");
        missingInfo.Reason.Should().Be("The file missing.torrent wasn't found.");
    }

    [Fact]
    public async Task AddTorrentFile_SkippedFilesAreNotDownloaded() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Choice", ("big.bin", 64_000), ("small.bin", 8_000));
        var files = (await service.ReadTorrentFileAsync(torrent.TorrentPath)).Files;
        var big = files.Single(file => file.Path == "big.bin").Index;

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads, new HashSet<int> { big });

        result.Outcome.Should().Be(AddOutcome.Added);
        var manager = service.EntryOf(torrent.Id)!.Manager;
        manager.Files.Single(file => file.Path == "big.bin").Priority.Should().Be(Priority.DoNotDownload);
        manager.Files.Single(file => file.Path == "small.bin").Priority.Should().NotBe(Priority.DoNotDownload);
        service.GetInfo(torrent.Id)!.Size.Should().Be(8_000, "the size counts only the wanted files");
    }

    [Fact]
    public async Task ACompleteTorrentGoingFromHashingToSeeding_DoesNotRaiseFinished() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Restored", ("r1.bin", 40_000), ("r2.bin", 5_000));

        // The data is already in place, as for a torrent restored at startup: it's checked, then seeds.
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Sources);
        var info = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        info.IsComplete.Should().BeTrue();
        info.Progress.Should().Be(1);
        info.TimeLeft.Should().Be(TimeSpan.Zero);
        _host.Finished.Should().BeEmpty("a torrent that was already complete hasn't just finished");
    }

    [Fact]
    public async Task HandleStateChanged_RaisesFinishedOnlyForDownloadingToSeeding() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Done", ("d.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
        var entry = service.EntryOf(torrent.Id)!;

        await service.HandleStateChangedAsync(entry, TorrentState.Hashing, TorrentState.Seeding);
        await service.HandleStateChangedAsync(entry, TorrentState.Starting, TorrentState.Seeding);
        _host.Finished.Should().BeEmpty();

        await service.HandleStateChangedAsync(entry, TorrentState.Downloading, TorrentState.Seeding);
        _host.Finished.Should().ContainSingle().Which.Id.Should().Be(torrent.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://example.com/file.torrent")]
    [InlineData("magnet:?dn=no+hash")]
    [InlineData("magnet:?xt=urn:btih:nothex")]
    public async Task AddMagnet_AnInvalidLink_IsRefusedWithAReason(string uri) {
        var service = CreateService();

        var result = await service.AddMagnetAsync(uri, _host.Downloads);

        result.Outcome.Should().Be(AddOutcome.Invalid);
        result.Reason.Should().Be("This isn't a valid magnet link.");
        service.GetSnapshot().Should().BeEmpty();
        _host.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task AddTorrentFile_ABrokenFile_IsRefusedWithAReason() {
        var service = CreateService();
        var broken = Path.Combine(_host.Sources, "broken.torrent");
        await File.WriteAllBytesAsync(broken, [0x64, 0x34, 0x3a], TestContext.Current.CancellationToken);

        var result = await service.AddTorrentFileAsync(broken, _host.Downloads);

        result.Outcome.Should().Be(AddOutcome.Invalid);
        result.Reason.Should().Be("broken.torrent isn't a valid torrent file.");
        service.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task AFolderThatCanBeCreated_IsCreated() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Fresh", ("f.bin", 20_000));
        var folder = Path.Combine(_host.Root, "new", "nested");

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, folder);

        result.Outcome.Should().Be(AddOutcome.Added);
        Directory.Exists(folder).Should().BeTrue();
    }

    [Fact]
    public async Task AFolderThatCannotBeCreated_IsRefusedWithAReason() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Nowhere", ("n.bin", 20_000));
        var file = Path.Combine(_host.Root, "a-file");
        await File.WriteAllTextAsync(file, "in the way", TestContext.Current.CancellationToken);
        var folder = Path.Combine(file, "downloads");

        var fromFile = await service.AddTorrentFileAsync(torrent.TorrentPath, folder);
        var fromMagnet = await service.AddMagnetAsync(torrent.MagnetLink, folder);

        fromFile.Outcome.Should().Be(AddOutcome.Invalid);
        fromFile.Reason.Should().Be($"Can't use the folder {folder}.");
        fromMagnet.Outcome.Should().Be(AddOutcome.Invalid);
        service.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task PauseAndResume_StopAndStartTheTorrent() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Pausable", ("p.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);

        await service.PauseAsync(torrent.Id);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(torrent.Id)!.UserPaused.Should().BeTrue();

        await service.ResumeAsync(torrent.Id);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);
        service.EntryOf(torrent.Id)!.UserPaused.Should().BeFalse();
    }

    [Fact]
    public async Task Pause_StillPauses_WhenTheFastResumeFileIsBusy() {
        // MonoTorrent writes this file without waiting as a torrent starts seeding, so a pause that comes at once
        // can find it in use. Holding it open makes that happen every time.
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Busy", ("b.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        using (await EngineTestHost.HoldFastResumeFileAsync(service, torrent.Id)) {
            await service.PauseAsync(torrent.Id);
        }

        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(torrent.Id)!.UserPaused.Should().BeTrue();

        await service.ResumeAsync(torrent.Id);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
    }

    [Fact]
    public async Task APauseRightAfterAResume_LeavesTheTorrentStopped() {
        // MonoTorrent's start sets the torrent's next mode when it's done, even when a stop came in meanwhile: the
        // torrent runs on and the stop fails. The pause must stand all the same.
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Flicker", ("f.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        for (var round = 0; round < 10; round++) {
            await service.PauseAsync(torrent.Id);
            await service.ResumeAsync(torrent.Id);
            await Task.Delay(round * 3, TestContext.Current.CancellationToken);
            await service.PauseAsync(torrent.Id);

            await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Paused);
            await Task.Delay(200, TestContext.Current.CancellationToken);
            service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped, $"round {round}");
        }
    }

    [Fact]
    public async Task Pause_StillStops_WhenAFinishingStartRunsTheTorrentAgainAndTheFastResumeFileIsBusy() {
        // MonoTorrent's start writes the fast-resume file and then runs the torrent, even when a stop came in
        // meanwhile; the stop's own write of the file then fails, and the torrent isn't stopped.
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Undone", ("u.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        await EngineTestHost.WaitForFastResumeWriteAsync(service, torrent.Id);
        var stops = 0;
        service.StopManager = EngineTestHost.StopUndoneOnce(_ => Interlocked.Increment(ref stops));

        await service.PauseAsync(torrent.Id);

        stops.Should().Be(2, "the stop the start undid is made again");
        var manager = service.EntryOf(torrent.Id)!.Manager;
        manager.State.Should().Be(TorrentState.Stopped);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(torrent.Id)!.UserPaused.Should().BeTrue();

        await Task.Delay(300, TestContext.Current.CancellationToken);
        manager.State.Should().Be(TorrentState.Stopped, "nothing runs it again");
    }

    [Fact]
    public async Task PauseAllAndResumeAll_ActOnEveryTorrent() {
        var service = CreateService();

        foreach (var name in new[] { "One", "Two" }) {
            var torrent = await TestTorrents.CreateAsync(_host.Sources, name, ("f.bin", 20_000));
            await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
        }

        await service.PauseAllAsync();
        service.GetSnapshot().Select(info => info.Status).Should().AllBeEquivalentTo(TorrentStatus.Paused);

        await service.ResumeAllAsync();
        service.GetSnapshot().Select(info => info.Status).Should().NotContain(TorrentStatus.Paused);
    }

    [Fact]
    public async Task UnknownIds_AreIgnored() {
        var service = CreateService();

        var act = async () => {
            await service.PauseAsync("0123");
            await service.ResumeAsync("0123");
            await service.RemoveAsync("0123", deleteFiles: true);
        };

        await act.Should().NotThrowAsync();
        service.GetInfo("0123").Should().BeNull();
    }

    [Fact]
    public async Task Remove_KeepingFiles_LeavesTheDataAndForgetsTheTorrent() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Keep", ("k.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Sources);
        var metadataPath = MetadataPath(service, torrent);

        await service.RemoveAsync(torrent.Id, deleteFiles: false);

        service.GetSnapshot().Should().BeEmpty();
        File.Exists(Path.Combine(torrent.DataFolder, "k.bin")).Should().BeTrue();
        File.Exists(metadataPath).Should().BeFalse("the cache entries go with the torrent");
        (await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Sources)).Outcome
            .Should().Be(AddOutcome.Added, "a removed torrent can be added again");
    }

    [Fact]
    public async Task Remove_DeletingFiles_DeletesTheDataAndItsEmptyFolders() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(
            _host.Sources, "Delete", ("d.bin", 20_000), (Path.Combine("sub", "e.bin"), 5_000)
        );
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Sources);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        await service.RemoveAsync(torrent.Id, deleteFiles: true);

        service.GetSnapshot().Should().BeEmpty();
        Directory.Exists(torrent.DataFolder).Should().BeFalse();
        Directory.Exists(_host.Sources).Should().BeTrue("the folder the torrent was saved in stays");
        File.Exists(torrent.TorrentPath).Should().BeTrue();
    }

    [Fact]
    public async Task ATorrentFileThatDoesNotFit_IsRefusedAndNothingIsAdded() {
        _host.FreeSpace.BytesFree = 10_000;
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Huge", ("h.bin", 40_000));

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);

        result.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        result.Name.Should().Be("Huge");
        result.BytesNeeded.Should().Be(40_000);
        result.BytesFree.Should().Be(10_000);
        result.Drive.Should().Be(DiskSpaceChecker.DriveOf(_host.Downloads));
        result.Reason.Should().Be(new DiskSpaceShortage(40_000, 10_000, result.Drive!).Describe());
        service.GetSnapshot().Should().BeEmpty();
        _host.Added.Should().BeEmpty();

        _host.FreeSpace.BytesFree = Plenty;
        (await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads)).Outcome
            .Should().Be(AddOutcome.Added, "nothing of the refused torrent was left behind");
    }

    [Fact]
    public async Task SkippedFiles_AreLeftOutOfTheSpaceCheck() {
        _host.FreeSpace.BytesFree = 20_000;
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Partial", ("big.bin", 64_000), ("small.bin", 8_000));
        var big = (await service.ReadTorrentFileAsync(torrent.TorrentPath)).Files.Single(file => file.Path == "big.bin").Index;

        var everything = await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
        var withoutBig = await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads, new HashSet<int> { big });

        everything.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        everything.BytesNeeded.Should().Be(72_000);
        withoutBig.Outcome.Should().Be(AddOutcome.Added);
    }

    [Fact]
    public async Task TwoTorrentsThatFitAloneButNotTogether_TheSecondIsRefused() {
        _host.FreeSpace.BytesFree = 100_000;
        var service = CreateService();
        var first = await TestTorrents.CreateAsync(_host.Sources, "First", ("a.bin", 60_000));
        var second = await TestTorrents.CreateAsync(_host.Sources, "Second", ("b.bin", 60_000));

        var firstResult = await service.AddTorrentFileAsync(first.TorrentPath, _host.Downloads);
        var secondResult = await service.AddTorrentFileAsync(second.TorrentPath, _host.Downloads);

        firstResult.Outcome.Should().Be(AddOutcome.Added);
        secondResult.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        secondResult.BytesFree.Should().Be(40_000, "the first torrent still needs 60,000 of the 100,000 bytes");
    }

    [Fact]
    public async Task AMagnetLinkWhoseDetailsShowItDoesNotFit_IsStoppedWithTheError() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Surprise", ("s.bin", 40_000));
        CacheMetadata(service, torrent);
        await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads);
        var entry = service.EntryOf(torrent.Id)!;

        // The details "arrive" while the drive has filled up in the meantime.
        _host.FreeSpace.BytesFree = 1_000;
        await service.HandleStateChangedAsync(entry, TorrentState.Metadata, TorrentState.Starting);

        var expected = new DiskSpaceShortage(40_000, 1_000, DiskSpaceChecker.DriveOf(_host.Downloads)).Describe();
        var info = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Error);
        info.ErrorText.Should().Be(expected);
        entry.Manager.State.Should().Be(TorrentState.Stopped);
        _host.Failed.Should().ContainSingle().Which.ErrorText.Should().Be(expected);
    }

    [Fact]
    public async Task AMagnetLinkWhoseDetailsAreAlreadyKnown_IsCheckedWhenAdded() {
        _host.FreeSpace.BytesFree = 1_000;
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Known", ("k.bin", 40_000));
        CacheMetadata(service, torrent);

        var result = await service.AddMagnetAsync(torrent.MagnetLink, _host.Downloads);

        result.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        service.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task Resume_ChecksTheSpaceAgain() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Later", ("l.bin", 40_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);
        await service.PauseAsync(torrent.Id);

        _host.FreeSpace.BytesFree = 1_000;
        await service.ResumeAsync(torrent.Id);

        var refused = service.GetInfo(torrent.Id)!;
        refused.Status.Should().Be(TorrentStatus.Error);
        refused.ErrorText.Should().StartWith("Not enough disk space: needs ");
        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        _host.Failed.Should().ContainSingle();

        // Still too small: refused again with the same message.
        await service.ResumeAsync(torrent.Id);
        service.GetInfo(torrent.Id)!.ErrorText.Should().Be(refused.ErrorText);
        _host.Failed.Should().HaveCount(2);

        _host.FreeSpace.BytesFree = Plenty;
        await service.ResumeAsync(torrent.Id);
        var resumed = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);
        resumed.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task WithTheSettingOff_NothingIsChecked() {
        _host.FreeSpace.BytesFree = 0;
        var service = CreateService(TestOptions with { ReserveDiskSpace = false });
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Unchecked", ("u.bin", 40_000));

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads);

        result.Outcome.Should().Be(AddOutcome.Added);
        _host.FreeSpace.Asked.Should().BeEmpty();
        _host.BuilderOf(service).PreallocateFiles.Should().BeFalse();
    }

    [Fact]
    public async Task ApplyOptions_APortChangeWhileBound_KeepsTheBoundAddress() {
        var service = CreateService();
        var port = FreePort();

        await service.ApplyOptionsAsync(TestOptions with { Port = port, MaximumConnections = 33 });

        service.EngineSettings.ListenEndPoints["ipv4"].Should().Be(new IPEndPoint(IPAddress.Loopback, port));
        service.EngineSettings.ListenEndPoints.Should().ContainSingle();
        service.EngineSettings.DhtEndPoint.Should().BeNull("DHT is off in these tests");
        service.EngineSettings.MaximumConnections.Should().Be(33);
    }

    [Fact]
    public async Task ApplyOptions_WhileBlocked_StillHasNoListenerAndNoDht() {
        var service = CreateService();
        _host.BindAddress.SetBlocked();

        await service.ApplyOptionsAsync(TestOptions with { Port = FreePort(), EnableDht = true });

        service.EngineSettings.ListenEndPoints.Should().BeEmpty();
        service.EngineSettings.DhtEndPoint.Should().BeNull();
    }

    [Fact]
    public async Task ApplyOptions_TheReserveDiskSpaceFlagReachesTheChecker() {
        var service = CreateService();
        service.DiskSpace.Enabled.Should().BeTrue();

        await service.ApplyOptionsAsync(TestOptions with { ReserveDiskSpace = false });

        service.DiskSpace.Enabled.Should().BeFalse();

        await service.ApplyOptionsAsync(TestOptions);

        service.DiskSpace.Enabled.Should().BeTrue();
    }

    [Fact]
    public async Task ApplyOptions_TheReserveDiskSpaceFlagDecidesHowTheNextFileIsCreated() {
        // A writer from the factories the service's engine was built with, as the engine makes its own.
        var service = CreateService();
        using var writer = _host.BuilderOf(service).CreateFactories().CreatePieceWriter(maxOpenFiles: 10);
        using var disk = new DiskThread();
        const long length = 4L * 1024 * 1024;

        async Task<string> CreateAsync(string name) {
            var file = new FakeTorrentFile(Path.Combine(_host.Downloads, name), length);
            await disk.RunAsync(async () => {
                await writer.WriteAsync(file, 0, new byte[16 * 1024]);
                await writer.CloseAsync(file);
            });
            return file.FullPath;
        }

        var reserved = await CreateAsync("reserved.bin");
        await service.ApplyOptionsAsync(TestOptions with { ReserveDiskSpace = false });
        var sparse = await CreateAsync("sparse.bin");
        await service.ApplyOptionsAsync(TestOptions);
        var reservedAgain = await CreateAsync("reserved-again.bin");

        FileAllocation.IsSparse(reserved).Should().BeFalse();
        FileAllocation.AllocatedSize(reserved).Should().BeGreaterThanOrEqualTo(length);
        FileAllocation.IsSparse(sparse).Should().BeTrue();
        FileAllocation.AllocatedSize(sparse).Should().BeLessThan(length);
        FileAllocation.IsSparse(reservedAgain).Should().BeFalse();
        FileAllocation.AllocatedSize(reservedAgain).Should().BeGreaterThanOrEqualTo(length);
    }

    private TorrentService CreateService(EngineOptions? options = null) => _host.CreateService(options);

    /// <summary>Puts a torrent's metadata where the engine looks for a magnet link's details.</summary>
    private static void CacheMetadata(TorrentService service, TestTorrent torrent) {
        var path = MetadataPath(service, torrent);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, torrent.Metadata);
    }

    /// <summary>Where the engine keeps a torrent's metadata, as MonoTorrent's internal GetMetadataPath has it.</summary>
    private static string MetadataPath(TorrentService service, TestTorrent torrent) => Path.Combine(
        service.EngineSettings.MetadataCacheDirectory,
        Torrent.Load(torrent.Metadata).InfoHashes.V1OrV2.ToHex() + ".torrent"
    );

    private static Task<TorrentInfo> WaitForAsync(TorrentService service, string id, Func<TorrentInfo, bool> condition) =>
        EngineTestHost.WaitForAsync(service, id, condition);

    private static int FreePort() => EngineTestHost.FreePort();
}
