using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using MonoTorrent;
using MonoTorrent.Client;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;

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
    private const long Plenty = 1024L * 1024 * 1024;
    private static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(20);
    private static readonly EngineOptions TestOptions = new() { EnableDht = false };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
    private readonly string _sources;
    private readonly string _downloads;
    private readonly BindAddress _bindAddress = BindAddress.CreateFor(killSwitchEnabled: true);
    private readonly FakeFreeSpaceSource _freeSpace = new(Plenty);
    private readonly List<(EngineBuilder Builder, TorrentService Service)> _created = [];
    private readonly List<TorrentInfo> _added = [];
    private readonly List<TorrentInfo> _finished = [];
    private readonly List<TorrentInfo> _failed = [];

    public TorrentServiceTests() {
        _sources = Path.Combine(_root, "sources");
        _downloads = Path.Combine(_root, "downloads");
        Directory.CreateDirectory(_sources);
        _bindAddress.SetBound(IPAddress.Loopback, null);
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() {
        foreach (var (builder, service) in _created) {
            await service.DisposeAsync();
            builder.Dispose();
        }

        DeleteRoot();
    }

    [Fact]
    public async Task AddTorrentFile_AddsStartsAndListsIt() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Alpha", ("alpha.bin", 40_000));

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);

        result.Outcome.Should().Be(AddOutcome.Added);
        result.Id.Should().Be(torrent.Id);
        result.Name.Should().Be("Alpha");
        var info = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);
        info.Name.Should().Be("Alpha");
        info.Size.Should().Be(40_000);
        info.SavePath.Should().Be(Path.GetFullPath(_downloads));
        info.IsComplete.Should().BeFalse();
        info.TimeLeft.Should().BeNull("nothing is downloading, so the time left is unknown");
        info.ErrorText.Should().BeNull();
        _added.Select(added => added.Id).Should().Equal(torrent.Id);
    }

    [Fact]
    public async Task AddMagnet_AddsItWhileItsDetailsAreUnknown() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Magnetic", ("m.bin", 20_000));

        var result = await service.AddMagnetAsync(torrent.MagnetLink, _downloads);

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
        var torrent = await TestTorrents.CreateAsync(_sources, "Twice", ("t.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);

        var file = await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);
        var magnet = await service.AddMagnetAsync(torrent.MagnetLink, _downloads);

        file.Outcome.Should().Be(AddOutcome.AlreadyPresent);
        file.Id.Should().Be(torrent.Id);
        file.Name.Should().Be("Twice");
        magnet.Outcome.Should().Be(AddOutcome.AlreadyPresent, "a magnet link to a torrent already in the list is a duplicate");
        service.GetSnapshot().Should().ContainSingle();
        _added.Should().ContainSingle();
    }

    [Fact]
    public async Task DuplicateMagnet_IsAlreadyPresent() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "MagnetTwice", ("m.bin", 20_000));
        await service.AddMagnetAsync(torrent.MagnetLink, _downloads);

        var again = await service.AddMagnetAsync(torrent.MagnetLink, _downloads);

        again.Outcome.Should().Be(AddOutcome.AlreadyPresent);
        again.Id.Should().Be(torrent.Id);
    }

    [Fact]
    public async Task GetSnapshot_IsInAddedOrder() {
        var service = CreateService();
        var ids = new List<string>();

        foreach (var name in new[] { "Charlie", "Alpha", "Bravo" }) {
            var torrent = await TestTorrents.CreateAsync(_sources, name, ("f.bin", 20_000));
            await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);
            ids.Add(torrent.Id);
        }

        service.GetSnapshot().Select(info => info.Id).Should().Equal(ids);
    }

    [Fact]
    public async Task ReadTorrentFile_ListsTheFilesAndAddsNothing() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(
            _sources, "Season", ("Episode 1.mkv", 30_000), (Path.Combine("Extras", "Interview.mkv"), 10_000)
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
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task ReadTorrentFile_ABrokenOrMissingFile_GivesAReason() {
        var service = CreateService();
        var broken = Path.Combine(_sources, "broken.torrent");
        await File.WriteAllTextAsync(broken, "this is not bencoded", TestContext.Current.CancellationToken);

        var brokenInfo = await service.ReadTorrentFileAsync(broken);
        var missingInfo = await service.ReadTorrentFileAsync(Path.Combine(_sources, "missing.torrent"));

        brokenInfo.IsValid.Should().BeFalse();
        brokenInfo.Reason.Should().Be("broken.torrent isn't a valid torrent file.");
        missingInfo.Reason.Should().Be("The file missing.torrent wasn't found.");
    }

    [Fact]
    public async Task AddTorrentFile_SkippedFilesAreNotDownloaded() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Choice", ("big.bin", 64_000), ("small.bin", 8_000));
        var files = (await service.ReadTorrentFileAsync(torrent.TorrentPath)).Files;
        var big = files.Single(file => file.Path == "big.bin").Index;

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads, new HashSet<int> { big });

        result.Outcome.Should().Be(AddOutcome.Added);
        var manager = service.EntryOf(torrent.Id)!.Manager;
        manager.Files.Single(file => file.Path == "big.bin").Priority.Should().Be(Priority.DoNotDownload);
        manager.Files.Single(file => file.Path == "small.bin").Priority.Should().NotBe(Priority.DoNotDownload);
        service.GetInfo(torrent.Id)!.Size.Should().Be(8_000, "the size counts only the wanted files");
    }

    [Fact]
    public async Task ACompleteTorrentGoingFromHashingToSeeding_DoesNotRaiseFinished() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Restored", ("r1.bin", 40_000), ("r2.bin", 5_000));

        // The data is already in place, as for a torrent restored at startup: it's checked, then seeds.
        await service.AddTorrentFileAsync(torrent.TorrentPath, _sources);
        var info = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        info.IsComplete.Should().BeTrue();
        info.Progress.Should().Be(1);
        info.TimeLeft.Should().Be(TimeSpan.Zero);
        _finished.Should().BeEmpty("a torrent that was already complete hasn't just finished");
    }

    [Fact]
    public async Task HandleStateChanged_RaisesFinishedOnlyForDownloadingToSeeding() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Done", ("d.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);
        var entry = service.EntryOf(torrent.Id)!;

        await service.HandleStateChangedAsync(entry, TorrentState.Hashing, TorrentState.Seeding);
        await service.HandleStateChangedAsync(entry, TorrentState.Starting, TorrentState.Seeding);
        _finished.Should().BeEmpty();

        await service.HandleStateChangedAsync(entry, TorrentState.Downloading, TorrentState.Seeding);
        _finished.Should().ContainSingle().Which.Id.Should().Be(torrent.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("https://example.com/file.torrent")]
    [InlineData("magnet:?dn=no+hash")]
    [InlineData("magnet:?xt=urn:btih:nothex")]
    public async Task AddMagnet_AnInvalidLink_IsRefusedWithAReason(string uri) {
        var service = CreateService();

        var result = await service.AddMagnetAsync(uri, _downloads);

        result.Outcome.Should().Be(AddOutcome.Invalid);
        result.Reason.Should().Be("This isn't a valid magnet link.");
        service.GetSnapshot().Should().BeEmpty();
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task AddTorrentFile_ABrokenFile_IsRefusedWithAReason() {
        var service = CreateService();
        var broken = Path.Combine(_sources, "broken.torrent");
        await File.WriteAllBytesAsync(broken, [0x64, 0x34, 0x3a], TestContext.Current.CancellationToken);

        var result = await service.AddTorrentFileAsync(broken, _downloads);

        result.Outcome.Should().Be(AddOutcome.Invalid);
        result.Reason.Should().Be("broken.torrent isn't a valid torrent file.");
        service.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task AFolderThatCanBeCreated_IsCreated() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Fresh", ("f.bin", 20_000));
        var folder = Path.Combine(_root, "new", "nested");

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, folder);

        result.Outcome.Should().Be(AddOutcome.Added);
        Directory.Exists(folder).Should().BeTrue();
    }

    [Fact]
    public async Task AFolderThatCannotBeCreated_IsRefusedWithAReason() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Nowhere", ("n.bin", 20_000));
        var file = Path.Combine(_root, "a-file");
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
        var torrent = await TestTorrents.CreateAsync(_sources, "Pausable", ("p.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);

        await service.PauseAsync(torrent.Id);
        service.GetInfo(torrent.Id)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(torrent.Id)!.UserPaused.Should().BeTrue();

        await service.ResumeAsync(torrent.Id);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);
        service.EntryOf(torrent.Id)!.UserPaused.Should().BeFalse();
    }

    [Fact]
    public async Task PauseAllAndResumeAll_ActOnEveryTorrent() {
        var service = CreateService();

        foreach (var name in new[] { "One", "Two" }) {
            var torrent = await TestTorrents.CreateAsync(_sources, name, ("f.bin", 20_000));
            await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);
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
        var torrent = await TestTorrents.CreateAsync(_sources, "Keep", ("k.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _sources);
        var metadataPath = MetadataPath(service, torrent);

        await service.RemoveAsync(torrent.Id, deleteFiles: false);

        service.GetSnapshot().Should().BeEmpty();
        File.Exists(Path.Combine(torrent.DataFolder, "k.bin")).Should().BeTrue();
        File.Exists(metadataPath).Should().BeFalse("the cache entries go with the torrent");
        (await service.AddTorrentFileAsync(torrent.TorrentPath, _sources)).Outcome
            .Should().Be(AddOutcome.Added, "a removed torrent can be added again");
    }

    [Fact]
    public async Task Remove_DeletingFiles_DeletesTheDataAndItsEmptyFolders() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(
            _sources, "Delete", ("d.bin", 20_000), (Path.Combine("sub", "e.bin"), 5_000)
        );
        await service.AddTorrentFileAsync(torrent.TorrentPath, _sources);
        await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        await service.RemoveAsync(torrent.Id, deleteFiles: true);

        service.GetSnapshot().Should().BeEmpty();
        Directory.Exists(torrent.DataFolder).Should().BeFalse();
        Directory.Exists(_sources).Should().BeTrue("the folder the torrent was saved in stays");
        File.Exists(torrent.TorrentPath).Should().BeTrue();
    }

    [Fact]
    public async Task ATorrentFileThatDoesNotFit_IsRefusedAndNothingIsAdded() {
        _freeSpace.BytesFree = 10_000;
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Huge", ("h.bin", 40_000));

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);

        result.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        result.Name.Should().Be("Huge");
        result.BytesNeeded.Should().Be(40_000);
        result.BytesFree.Should().Be(10_000);
        result.Drive.Should().Be(DiskSpaceChecker.DriveOf(_downloads));
        result.Reason.Should().Be(new DiskSpaceShortage(40_000, 10_000, result.Drive!).Describe());
        service.GetSnapshot().Should().BeEmpty();
        _added.Should().BeEmpty();

        _freeSpace.BytesFree = Plenty;
        (await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads)).Outcome
            .Should().Be(AddOutcome.Added, "nothing of the refused torrent was left behind");
    }

    [Fact]
    public async Task SkippedFiles_AreLeftOutOfTheSpaceCheck() {
        _freeSpace.BytesFree = 20_000;
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Partial", ("big.bin", 64_000), ("small.bin", 8_000));
        var big = (await service.ReadTorrentFileAsync(torrent.TorrentPath)).Files.Single(file => file.Path == "big.bin").Index;

        var everything = await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);
        var withoutBig = await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads, new HashSet<int> { big });

        everything.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        everything.BytesNeeded.Should().Be(72_000);
        withoutBig.Outcome.Should().Be(AddOutcome.Added);
    }

    [Fact]
    public async Task TwoTorrentsThatFitAloneButNotTogether_TheSecondIsRefused() {
        _freeSpace.BytesFree = 100_000;
        var service = CreateService();
        var first = await TestTorrents.CreateAsync(_sources, "First", ("a.bin", 60_000));
        var second = await TestTorrents.CreateAsync(_sources, "Second", ("b.bin", 60_000));

        var firstResult = await service.AddTorrentFileAsync(first.TorrentPath, _downloads);
        var secondResult = await service.AddTorrentFileAsync(second.TorrentPath, _downloads);

        firstResult.Outcome.Should().Be(AddOutcome.Added);
        secondResult.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        secondResult.BytesFree.Should().Be(40_000, "the first torrent still needs 60,000 of the 100,000 bytes");
    }

    [Fact]
    public async Task AMagnetLinkWhoseDetailsShowItDoesNotFit_IsStoppedWithTheError() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Surprise", ("s.bin", 40_000));
        CacheMetadata(service, torrent);
        await service.AddMagnetAsync(torrent.MagnetLink, _downloads);
        var entry = service.EntryOf(torrent.Id)!;

        // The details "arrive" while the drive has filled up in the meantime.
        _freeSpace.BytesFree = 1_000;
        await service.HandleStateChangedAsync(entry, TorrentState.Metadata, TorrentState.Starting);

        var expected = new DiskSpaceShortage(40_000, 1_000, DiskSpaceChecker.DriveOf(_downloads)).Describe();
        var info = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Error);
        info.ErrorText.Should().Be(expected);
        entry.Manager.State.Should().Be(TorrentState.Stopped);
        _failed.Should().ContainSingle().Which.ErrorText.Should().Be(expected);
    }

    [Fact]
    public async Task AMagnetLinkWhoseDetailsAreAlreadyKnown_IsCheckedWhenAdded() {
        _freeSpace.BytesFree = 1_000;
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Known", ("k.bin", 40_000));
        CacheMetadata(service, torrent);

        var result = await service.AddMagnetAsync(torrent.MagnetLink, _downloads);

        result.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        service.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task Resume_ChecksTheSpaceAgain() {
        var service = CreateService();
        var torrent = await TestTorrents.CreateAsync(_sources, "Later", ("l.bin", 40_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);
        await service.PauseAsync(torrent.Id);

        _freeSpace.BytesFree = 1_000;
        await service.ResumeAsync(torrent.Id);

        var refused = service.GetInfo(torrent.Id)!;
        refused.Status.Should().Be(TorrentStatus.Error);
        refused.ErrorText.Should().StartWith("Not enough disk space: needs ");
        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        _failed.Should().ContainSingle();

        // Still too small: refused again with the same message.
        await service.ResumeAsync(torrent.Id);
        service.GetInfo(torrent.Id)!.ErrorText.Should().Be(refused.ErrorText);
        _failed.Should().HaveCount(2);

        _freeSpace.BytesFree = Plenty;
        await service.ResumeAsync(torrent.Id);
        var resumed = await WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Downloading);
        resumed.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task WithTheSettingOff_NothingIsChecked() {
        _freeSpace.BytesFree = 0;
        var service = CreateService(TestOptions with { ReserveDiskSpace = false });
        var torrent = await TestTorrents.CreateAsync(_sources, "Unchecked", ("u.bin", 40_000));

        var result = await service.AddTorrentFileAsync(torrent.TorrentPath, _downloads);

        result.Outcome.Should().Be(AddOutcome.Added);
        _freeSpace.Asked.Should().BeEmpty();
        service.EngineSettings.FileCreationOptions.Should().Be(MonoTorrent.PieceWriter.FileCreationOptions.PreferSparse);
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
        _bindAddress.SetBlocked();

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
        service.EngineSettings.FileCreationOptions.Should().Be(MonoTorrent.PieceWriter.FileCreationOptions.PreferSparse);

        await service.ApplyOptionsAsync(TestOptions);

        service.DiskSpace.Enabled.Should().BeTrue();
        service.EngineSettings.FileCreationOptions.Should().Be(MonoTorrent.PieceWriter.FileCreationOptions.PreferPreallocation);
    }

    private TorrentService CreateService(EngineOptions? options = null) {
        var builder = new EngineBuilder(_bindAddress, Path.Combine(_root, "cache" + _created.Count));
        var service = new TorrentService(builder, options ?? TestOptions, _freeSpace);
        service.TorrentAdded += (_, info) => Record(_added, info);
        service.TorrentFinished += (_, info) => Record(_finished, info);
        service.TorrentFailed += (_, info) => Record(_failed, info);
        _created.Add((builder, service));
        return service;
    }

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

    private static void Record(List<TorrentInfo> list, TorrentInfo info) {
        lock (list) {
            list.Add(info);
        }
    }

    private static async Task<TorrentInfo> WaitForAsync(TorrentService service, string id, Func<TorrentInfo, bool> condition) {
        using var timeout = new CancellationTokenSource(WaitTimeout);
        TorrentInfo? last = null;

        try {
            while (true) {
                last = service.GetInfo(id);

                if (last is not null && condition(last)) {
                    return last;
                }

                await Task.Delay(50, timeout.Token);
            }
        } catch (OperationCanceledException) {
            throw new TimeoutException($"Torrent {id} didn't get there in {WaitTimeout}; last seen: {last}");
        }
    }

    private static int FreePort() {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private void DeleteRoot() {
        for (var attempt = 0; attempt < 5 && Directory.Exists(_root); attempt++) {
            try {
                Directory.Delete(_root, recursive: true);
            } catch (IOException) {
                Thread.Sleep(200);
            } catch (UnauthorizedAccessException) {
                Thread.Sleep(200);
            }
        }
    }
}
