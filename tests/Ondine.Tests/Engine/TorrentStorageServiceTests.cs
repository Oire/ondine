using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using MonoTorrent;
using MonoTorrent.Client;
using Oire.Ondine.Engine;
using Serilog.Events;

namespace Oire.Ondine.Tests.Engine;

/// <summary>
/// <see cref="TorrentStorageService"/> on its own, in a temporary data folder, and <see cref="TorrentService"/>
/// saving to it and restoring from it across a simulated restart.
/// </summary>
public sealed class TorrentStorageServiceTests: IAsyncLifetime {
    private const string MagnetLink = "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=Example";

    private readonly EngineTestHost _host = new();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public void Load_WithNoList_GivesNoTorrents() {
        var storage = _host.CreateStorage();

        storage.Load().Should().BeEmpty();
        File.Exists(storage.ListFile).Should().BeFalse("loading alone writes nothing");
    }

    [Fact]
    public void RoundTrip_KeepsEveryHoldAndTheTotals() {
        var storage = _host.CreateStorage();
        var copy = storage.StoreTorrentFile("aa11", [1, 2, 3]);
        StoredTorrent[] torrents = [
            new() {
                Id = "aa11",
                Source = copy,
                SaveFolder = @"D:\Downloads",
                SkippedFiles = [0, 3],
                UserPaused = true,
                PausedByBlock = true,
                PausedByMetered = true,
                NoSpaceError = "Not enough disk space: needs 18 GB, 7 GB free on D:",
                ResumedPastGoal = true,
                Added = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc),
                UploadedBytes = 12_345_678_901,
                DownloadedBytes = 9_876_543_210,
                SeedingSeconds = 86_400,
            },
            new() {
                Id = "0123456789abcdef0123456789abcdef01234567",
                Source = TorrentSource.FromMagnet(MagnetLink),
                SaveFolder = @"C:\Users\Test\Downloads",
                Added = new DateTime(2026, 11, 26, 8, 30, 0, DateTimeKind.Utc),
            },
        ];

        storage.Save(torrents).Should().BeTrue();
        var loaded = new TorrentStorageService(storage.DataFolder).Load();

        loaded.Should().BeEquivalentTo(torrents, options => options.WithStrictOrdering());
        loaded[0].Added.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Save_WritesTheDocumentedShape() {
        var storage = _host.CreateStorage();

        storage.Save([
            new StoredTorrent {
                Id = "abc",
                Source = TorrentSource.FromMagnet(MagnetLink),
                SaveFolder = @"C:\Downloads",
                Added = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc),
            },
        ]).Should().BeTrue();

        using var document = JsonDocument.Parse(File.ReadAllText(storage.ListFile));
        var root = document.RootElement;
        root.GetProperty("version").GetInt32().Should().Be(1);
        var torrent = root.GetProperty("torrents")[0];
        torrent.GetProperty("id").GetString().Should().Be("abc");
        torrent.GetProperty("source").GetProperty("kind").GetString().Should().Be("Magnet");
        torrent.GetProperty("source").GetProperty("value").GetString().Should().Be(MagnetLink);
        torrent.GetProperty("saveFolder").GetString().Should().Be(@"C:\Downloads");
        torrent.GetProperty("skippedFiles").GetArrayLength().Should().Be(0);
        torrent.GetProperty("noSpaceError").ValueKind.Should().Be(JsonValueKind.Null);
        torrent.GetProperty("added").GetString().Should().Be("2026-11-25T10:00:00Z");

        foreach (var name in new[] { "userPaused", "pausedByBlock", "pausedByMetered", "resumedPastGoal" }) {
            torrent.GetProperty(name).GetBoolean().Should().BeFalse(name);
        }

        foreach (var name in new[] { "uploadedBytes", "downloadedBytes", "seedingSeconds" }) {
            torrent.GetProperty(name).GetInt64().Should().Be(0, name);
        }

        Directory.GetFiles(storage.DataFolder, "*.tmp").Should().BeEmpty("the temporary file was moved into place");
    }

    [Fact]
    public void Load_IgnoresUnknownPropertiesAndFillsInMissingOnes() {
        var storage = _host.CreateStorage();
        Directory.CreateDirectory(storage.DataFolder);
        File.WriteAllText(storage.ListFile, $$"""
            { "version": 1, "future": true,
              "torrents": [ { "id": "abc", "source": { "kind": "Magnet", "value": "{{MagnetLink}}" },
                              "saveFolder": "C:\\Downloads", "labels": ["later"], "skippedFiles": null } ] }
            """);

        var torrent = storage.Load().Should().ContainSingle().Subject;

        torrent.Id.Should().Be("abc");
        torrent.SkippedFiles.Should().BeEmpty();
        torrent.UserPaused.Should().BeFalse();
        torrent.NoSpaceError.Should().BeNull();
        torrent.UploadedBytes.Should().Be(0);
    }

    [Fact]
    public void MissingProperties_TakeTheDeclaredDefaults() {
        var list = JsonSerializer.Deserialize(
            """{ "torrents": [ {}, { "source": {} } ] }""",
            TorrentStorageJsonContext.Default.StoredTorrentList
        )!;

        list.Version.Should().Be(StoredTorrentList.CurrentVersion);
        list.Torrents.Should().HaveCount(2);
        list.Torrents[0].Should().BeEquivalentTo(new StoredTorrent());
        list.Torrents[0].Id.Should().BeEmpty();
        list.Torrents[0].SaveFolder.Should().BeEmpty();
        list.Torrents[0].SkippedFiles.Should().NotBeNull().And.BeEmpty();
        list.Torrents[1].Source.Should().BeEquivalentTo(new TorrentSource());
        list.Torrents[1].Source!.Value.Should().BeEmpty();
    }

    [Fact]
    public void AnEmptyList_HasTheCurrentVersionAndNoTorrents() {
        var list = JsonSerializer.Deserialize("{}", TorrentStorageJsonContext.Default.StoredTorrentList)!;

        list.Version.Should().Be(StoredTorrentList.CurrentVersion);
        list.Torrents.Should().NotBeNull().And.BeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "version": 1 }""")]
    [InlineData("""{ "version": 1, "torrents": null }""")]
    public void Load_AListWithoutTorrents_GivesNoneAndKeepsTheFile(string json) {
        var storage = _host.CreateStorage();
        Directory.CreateDirectory(storage.DataFolder);
        File.WriteAllText(storage.ListFile, json);

        storage.Load().Should().BeEmpty();
        File.Exists(storage.ListFile + ".bak").Should().BeFalse("the list isn't damaged");
        File.ReadAllText(storage.ListFile).Should().Be(json);
    }

    [Fact]
    public void Load_ATorrentWithOnlyItsIdSourceAndFolder_GetsTheDefaultsForTheRest() {
        var storage = _host.CreateStorage();
        Directory.CreateDirectory(storage.DataFolder);
        File.WriteAllText(storage.ListFile, $$"""
            { "torrents": [ { "id": "abc", "source": { "kind": "Magnet", "value": "{{MagnetLink}}" },
                              "saveFolder": "C:\\Downloads" } ] }
            """);

        var torrent = storage.Load().Should().ContainSingle().Subject;

        torrent.Should().BeEquivalentTo(new StoredTorrent {
            Id = "abc",
            Source = TorrentSource.FromMagnet(MagnetLink),
            SaveFolder = @"C:\Downloads",
        });
    }

    [Fact]
    public void Load_ADamagedList_IsKeptAsBakAndReplacedByAnEmptyOne() {
        var (logger, sink) = CollectingSink.CreateLogger();
        var storage = new TorrentStorageService(Path.Combine(_host.Root, "damaged"), logger);
        Directory.CreateDirectory(storage.DataFolder);
        const string damaged = "{ \"version\": 1, \"torrents\": [ { \"id\": ";
        File.WriteAllText(storage.ListFile, damaged);

        var loaded = storage.Load();

        loaded.Should().BeEmpty();
        File.ReadAllText(storage.ListFile + ".bak").Should().Be(damaged);
        new TorrentStorageService(storage.DataFolder).Load().Should().BeEmpty();
        JsonElement.Parse(File.ReadAllText(storage.ListFile)).GetProperty("torrents").GetArrayLength()
            .Should().Be(0);
        sink.Events.Should().Contain(logged => logged.Level == LogEventLevel.Error);
        storage.Save([]).Should().BeTrue("a damaged list was set aside, so saving goes on");
    }

    [Fact]
    public void Load_AListAnotherProgramHolds_Throws_AndNothingIsSavedOverIt() {
        var (logger, sink) = CollectingSink.CreateLogger();
        var storage = new TorrentStorageService(Path.Combine(_host.Root, "held"), logger) {
            ReadRetryDelay = TimeSpan.FromMilliseconds(10),
        };
        Directory.CreateDirectory(storage.DataFolder);
        const string kept = "{ \"version\": 1, \"torrents\": [] }";
        File.WriteAllText(storage.ListFile, kept);

        using (new FileStream(storage.ListFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
            var loading = storage.Load;

            loading.Should().Throw<IOException>();
        }

        sink.Events.Count(logged => logged.Level == LogEventLevel.Warning)
            .Should().Be(TorrentStorageService.ReadAttempts - 1, "it's read again before giving up");
        sink.Events.Should().Contain(logged => logged.Level == LogEventLevel.Error);
        storage.Save([]).Should().BeFalse("the torrents in it weren't loaded");
        File.ReadAllText(storage.ListFile).Should().Be(kept);
    }

    [Fact]
    public async Task Load_AListHeldForAMoment_IsReadOnceItsFree() {
        var storage = _host.CreateStorage();
        var magnet = TorrentSource.FromMagnet(MagnetLink);
        storage.Save([new StoredTorrent { Id = "aa11", Source = magnet, SaveFolder = @"C:\D" }]).Should().BeTrue();
        var slow = new TorrentStorageService(storage.DataFolder, CollectingSink.CreateLogger().Logger) {
            ReadRetryDelay = TimeSpan.FromMilliseconds(300),
        };
        var held = new FileStream(slow.ListFile, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(async () => {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            await held.DisposeAsync();
        }, TestContext.Current.CancellationToken);

        var loaded = slow.Load();
        await release;

        loaded.Select(torrent => torrent.Id).Should().Equal("aa11");
        slow.Save(loaded).Should().BeTrue();
    }

    [Fact]
    public void Load_ADamagedListThatCantBeSetAside_Throws_AndNothingIsSavedOverIt() {
        var storage = new TorrentStorageService(Path.Combine(_host.Root, "stuck"), CollectingSink.CreateLogger().Logger);
        Directory.CreateDirectory(storage.DataFolder);
        const string damaged = "{ \"version\": 1, \"torrents\": [ { \"id\": ";
        File.WriteAllText(storage.ListFile, damaged);

        // A folder where the backup would go.
        Directory.CreateDirectory(storage.ListFile + ".bak");
        var loading = storage.Load;

        var thrown = loading.Should().Throw<Exception>().Which;
        (thrown is IOException or UnauthorizedAccessException).Should().BeTrue(thrown.ToString());
        storage.Save([]).Should().BeFalse();
        File.ReadAllText(storage.ListFile).Should().Be(damaged);
    }

    [Fact]
    public async Task TheService_AListThatCantBeRead_FailsTheRestore_AndKeepsTheListAsItWas() {
        var storage = new TorrentStorageService(Path.Combine(_host.Root, "unreadable")) {
            ReadRetryDelay = TimeSpan.FromMilliseconds(10),
        };
        var magnet = TorrentSource.FromMagnet(MagnetLink);
        storage.Save([new StoredTorrent { Id = "aa11", Source = magnet, SaveFolder = @"C:\D" }]).Should().BeTrue();
        var before = await File.ReadAllTextAsync(storage.ListFile, TestContext.Current.CancellationToken);
        var service = _host.CreateService(storage: storage, start: false);

        await using (new FileStream(storage.ListFile, FileMode.Open, FileAccess.Read, FileShare.None)) {
            var restoring = service.RestoreAsync;

            await restoring.Should().ThrowAsync<IOException>("the startup tells the user");
        }

        service.GetSnapshot().Should().BeEmpty();
        storage.Save([]).Should().BeFalse();
        (await File.ReadAllTextAsync(storage.ListFile, TestContext.Current.CancellationToken)).Should().Be(before);
    }

    [Fact]
    public void Load_AMissingTorrentCopy_SkipsThatEntryAndLogsIt() {
        var (logger, sink) = CollectingSink.CreateLogger();
        var storage = new TorrentStorageService(Path.Combine(_host.Root, "missing"), logger);
        var kept = storage.StoreTorrentFile("bb22", [4, 5, 6]);
        storage.Save([
            new StoredTorrent { Id = "aa11", Source = TorrentSource.FromFile(@"torrents\aa11.torrent"), SaveFolder = @"C:\D" },
            new StoredTorrent { Id = "bb22", Source = kept, SaveFolder = @"C:\D" },
        ]).Should().BeTrue();

        var loaded = storage.Load();

        loaded.Select(torrent => torrent.Id).Should().Equal("bb22");
        sink.Events.Should().Contain(logged =>
            logged.Level == LogEventLevel.Warning && logged.RenderMessage(null).Contains("aa11", StringComparison.Ordinal));
    }

    [Fact]
    public void Load_ATorrentCopyThatCantBeLookedAt_IsKeptAndLogged() {
        var (logger, sink) = CollectingSink.CreateLogger();
        var storage = new TorrentStorageService(Path.Combine(_host.Root, "denied"), logger);
        var denied = storage.StoreTorrentFile("aa11", [1, 2, 3]);
        storage.Save([new StoredTorrent { Id = "aa11", Source = denied, SaveFolder = @"C:\D" }]).Should().BeTrue();
        IReadOnlyList<StoredTorrent> loaded;

        using (FileReadDenial.Apply(storage.PathOf(denied))) {
            File.Exists(storage.PathOf(denied)).Should().BeFalse("File.Exists can't tell it from a missing file");
            loaded = storage.Load();
        }

        loaded.Select(torrent => torrent.Id).Should().Equal("aa11");
        sink.Events.Should().Contain(logged => logged.Level == LogEventLevel.Warning && logged.Exception is UnauthorizedAccessException);
    }

    [Fact]
    public void Load_ATorrentCopyThatIsAFolder_IsSkipped() {
        var storage = _host.CreateStorage();
        var source = TorrentSource.FromFile(@"torrents\aa11.torrent");
        Directory.CreateDirectory(storage.PathOf(source));
        storage.Save([new StoredTorrent { Id = "aa11", Source = source, SaveFolder = @"C:\D" }]).Should().BeTrue();

        storage.Load().Should().BeEmpty();
    }

    [Fact]
    public async Task TheService_ATorrentCopyThatCantBeLookedAtAtStartup_IsKeptForTheNextStart() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Denied", ("d.bin", 20_000));
        var source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata);
        storage.Save([new StoredTorrent { Id = torrent.Id, Source = source, SaveFolder = torrent.SeedFolder }]);
        var service = _host.CreateService(storage: storage, start: false);

        // A security tool or a broken permission keeps Ondine from seeing the copy for now.
        using (FileReadDenial.Apply(storage.PathOf(source))) {
            await service.RestoreAsync();
            await service.StartAsync();
            await service.SaveAsync();
        }

        service.GetSnapshot().Should().BeEmpty();
        storage.Load().Select(stored => stored.Id).Should().Equal([torrent.Id], "saving didn't drop it from the list");
        await _host.ShutDownAsync(service);

        var restarted = await _host.RestoreServiceAsync(storage);

        restarted.GetSnapshot().Select(info => info.Id).Should().Equal(torrent.Id);
    }

    [Fact]
    public void Load_SkipsEntriesWithoutIdSourceOrFolderAndDuplicates() {
        var storage = _host.CreateStorage();
        var magnet = TorrentSource.FromMagnet(MagnetLink);
        storage.Save([
            new StoredTorrent { Id = "", Source = magnet, SaveFolder = @"C:\D" },
            new StoredTorrent { Id = "a", Source = null, SaveFolder = @"C:\D" },
            new StoredTorrent { Id = "b", Source = magnet, SaveFolder = "" },
            new StoredTorrent { Id = "c", Source = magnet, SaveFolder = @"C:\D" },
            new StoredTorrent { Id = "C", Source = magnet, SaveFolder = @"C:\Other" },
        ]);

        storage.Load().Select(torrent => (torrent.Id, torrent.SaveFolder)).Should().Equal(("c", @"C:\D"));
    }

    [Fact]
    public void Save_WhenTheFolderCannotBeWritten_ReturnsFalse() {
        var blocker = Path.Combine(_host.Root, "a-file");
        File.WriteAllText(blocker, "in the way");
        var storage = new TorrentStorageService(Path.Combine(blocker, "data"), CollectingSink.CreateLogger().Logger);

        storage.Save([]).Should().BeFalse();
    }

    [Fact]
    public void StoreTorrentFile_KeepsACopyNamedAfterTheId() {
        var storage = _host.CreateStorage();

        var source = storage.StoreTorrentFile("cc33", [7, 8, 9]);

        source.Kind.Should().Be(TorrentSourceKind.File);
        source.Value.Should().Be(Path.Combine("torrents", "cc33.torrent"));
        storage.PathOf(source).Should().Be(Path.Combine(storage.DataFolder, "torrents", "cc33.torrent"));
        File.ReadAllBytes(storage.PathOf(source)).Should().Equal(7, 8, 9);
    }

    [Fact]
    public async Task Delete_RemovesTheCopyAndEveryCacheEntryAndNothingElse() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Gone", ("g.bin", 20_000));
        var other = await TestTorrents.CreateAsync(_host.Sources, "Stays", ("s.bin", 20_000));
        var hashes = Torrent.Load(torrent.Metadata).InfoHashes;
        var copy = storage.PathOf(storage.StoreTorrentFile(torrent.Id, torrent.Metadata));
        var otherCopy = storage.PathOf(storage.StoreTorrentFile(other.Id, other.Metadata));
        var cacheFiles = CacheFilesOf(storage, hashes);
        var otherCache = CacheFilesOf(storage, Torrent.Load(other.Metadata).InfoHashes);

        foreach (var path in cacheFiles.Concat(otherCache)) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, [1], TestContext.Current.CancellationToken);
        }

        storage.Delete(torrent.Id, hashes);

        File.Exists(copy).Should().BeFalse();
        cacheFiles.Should().AllSatisfy(path => File.Exists(path).Should().BeFalse(path));
        File.Exists(otherCopy).Should().BeTrue();
        otherCache.Should().AllSatisfy(path => File.Exists(path).Should().BeTrue(path));
    }

    [Fact]
    public void Totals_KeepGrowingAcrossTwoSimulatedSessions() {
        var storage = _host.CreateStorage();
        var start = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        // Session one: 1,000 bytes down, then seeding for an hour while 3,000 go up.
        var first = new TransferTotals();
        first.Fold(sent: 0, received: 1_000, seeding: true, start);
        first.Fold(sent: 3_000, received: 1_000, seeding: true, start.AddHours(1));
        storage.Save([Stored(first, start.AddHours(1))]);

        // Session two starts from what was saved; MonoTorrent's counters start from zero again.
        var saved = storage.Load().Single();
        var second = new TransferTotals(saved.UploadedBytes, saved.DownloadedBytes, TimeSpan.FromSeconds(saved.SeedingSeconds));
        var later = start.AddDays(1);
        second.Fold(sent: 0, received: 0, seeding: true, later);
        second.Fold(sent: 500, received: 0, seeding: true, later.AddMinutes(30));
        storage.Save([Stored(second, later.AddMinutes(30))]);

        var final = storage.Load().Single();
        final.UploadedBytes.Should().Be(3_500);
        final.DownloadedBytes.Should().Be(1_000);
        final.SeedingSeconds.Should().Be((long)TimeSpan.FromMinutes(90).TotalSeconds);
    }

    [Fact]
    public void Totals_ACounterResetWithinASession_IsNotLost() {
        var now = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var totals = new TransferTotals(uploaded: 100);

        totals.Fold(sent: 4_000, received: 2_000, seeding: false, now);
        // The torrent stopped (counters back to zero) and started again.
        totals.Fold(sent: 1_500, received: 0, seeding: false, now);

        totals.Peek(sent: 1_500, received: 0, now).Should().Be((5_600L, 2_000L, TimeSpan.Zero));
        totals.Peek(sent: 1_700, received: 50, now).Should().Be((5_800L, 2_050L, TimeSpan.Zero),
            "Peek counts what grew since the last fold without folding it");
    }

    [Fact]
    public void Totals_SeedingTimeCountsOnlyWhileSeeding() {
        var now = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
        var totals = new TransferTotals(seedingTime: TimeSpan.FromMinutes(5));

        totals.Fold(0, 0, seeding: false, now);
        totals.Fold(0, 0, seeding: true, now.AddMinutes(10));
        totals.Fold(0, 0, seeding: false, now.AddMinutes(25));
        totals.Fold(0, 0, seeding: false, now.AddMinutes(60));

        totals.Peek(0, 0, now.AddMinutes(90)).SeedingTime.Should().Be(TimeSpan.FromMinutes(20));
    }

    [Fact]
    public async Task TheService_SavesOnAddAndRestoresAfterARestart() {
        var storage = _host.CreateStorage();
        var service = _host.CreateService(storage: storage);
        var complete = await TestTorrents.CreateAsync(_host.Sources, "Complete", ("c.bin", 40_000));
        var magnet = await TestTorrents.CreateAsync(_host.Sources, "Magnet", ("m.bin", 20_000));
        await service.AddTorrentFileAsync(complete.TorrentPath, complete.SeedFolder);
        await service.AddMagnetAsync(magnet.MagnetLink, _host.Downloads);

        var saved = storage.Load();
        saved.Select(torrent => torrent.Id).Should().Equal(complete.Id, magnet.Id);
        saved[0].Source!.Kind.Should().Be(TorrentSourceKind.File);
        File.ReadAllBytes(storage.PathOf(saved[0].Source!)).Should().Equal(complete.Metadata);
        saved[1].Source.Should().Be(TorrentSource.FromMagnet(magnet.MagnetLink));
        saved[1].SaveFolder.Should().Be(Path.GetFullPath(_host.Downloads));
        saved.Select(torrent => torrent.Added).Should().AllBeEquivalentTo(_host.Time.GetUtcNow().UtcDateTime);

        await EngineTestHost.WaitForAsync(service, complete.Id, info => info.Status == TorrentStatus.Seeding);
        await service.PauseAsync(magnet.Id);
        storage.Load()[1].UserPaused.Should().BeTrue("a pause is saved at once");
        await _host.ShutDownAsync(service);

        var restarted = await _host.RestoreServiceAsync(storage);

        restarted.GetSnapshot().Select(info => info.Id).Should().Equal(complete.Id, magnet.Id);
        await EngineTestHost.WaitForAsync(restarted, complete.Id, info => info.Status == TorrentStatus.Seeding);
        restarted.GetInfo(magnet.Id)!.Status.Should().Be(TorrentStatus.Paused);
        restarted.EntryOf(magnet.Id)!.UserPaused.Should().BeTrue();
        restarted.EntryOf(magnet.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        _host.Added.Should().HaveCount(2, "restoring isn't adding");
        _host.Finished.Should().BeEmpty("a torrent that was already seeding hasn't just finished");
    }

    [Fact]
    public async Task TheService_AfterARestart_KeepsSkippedFiles() {
        var storage = _host.CreateStorage();
        var service = _host.CreateService(storage: storage);
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Picky", ("big.bin", 64_000), ("small.bin", 8_000));
        var big = (await service.ReadTorrentFileAsync(torrent.TorrentPath)).Files.Single(file => file.Path == "big.bin").Index;
        await service.AddTorrentFileAsync(torrent.TorrentPath, _host.Downloads, new HashSet<int> { big });
        await _host.ShutDownAsync(service);

        var restarted = await _host.RestoreServiceAsync(storage);

        var manager = restarted.EntryOf(torrent.Id)!.Manager;
        manager.Files.Single(file => file.Path == "big.bin").Priority.Should().Be(Priority.DoNotDownload);
        restarted.GetInfo(torrent.Id)!.Size.Should().Be(8_000);
    }

    [Fact]
    public async Task TheService_ANoSpaceErrorSurvivesARestart_SoTheTorrentDoesNotStart() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "TooBig", ("t.bin", 40_000));
        const string error = "Not enough disk space: needs 39.06 KB, 1000 bytes free on C:";
        storage.Save([
            new StoredTorrent {
                Id = torrent.Id,
                Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
                SaveFolder = _host.Downloads,
                NoSpaceError = error,
            },
        ]);
        var service = await _host.RestoreServiceAsync(storage);
        await Task.Delay(300, TestContext.Current.CancellationToken);

        var info = service.GetInfo(torrent.Id)!;
        info.Status.Should().Be(TorrentStatus.Error);
        info.ErrorText.Should().Be(error);
        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        storage.Load().Single().NoSpaceError.Should().Be(error, "it's saved again with the hold");
    }

    [Fact]
    public async Task TheService_AfterARestart_BlockedTorrentsWaitForTheFirstStart_AndMeteredOnesStayPaused() {
        var storage = _host.CreateStorage();
        var blocked = await TestTorrents.CreateAsync(_host.Sources, "Blocked", ("b.bin", 20_000));
        var metered = await TestTorrents.CreateAsync(_host.Sources, "Metered", ("m.bin", 20_000));
        storage.Save([
            new StoredTorrent {
                Id = blocked.Id, Source = storage.StoreTorrentFile(blocked.Id, blocked.Metadata),
                SaveFolder = _host.Downloads, PausedByBlock = true,
            },
            new StoredTorrent {
                Id = metered.Id, Source = storage.StoreTorrentFile(metered.Id, metered.Metadata),
                SaveFolder = _host.Downloads, PausedByMetered = true,
            },
        ]);
        var service = _host.CreateService(storage: storage, start: false);

        await service.RestoreAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(blocked.Id)!.Manager.State.Should().Be(TorrentState.Stopped, "nothing starts before the first start");
        service.GetInfo(blocked.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn);
        service.EntryOf(metered.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        var saved = storage.Load();
        saved.Single(torrent => torrent.Id == blocked.Id).PausedByBlock.Should().BeTrue();
        saved.Single(torrent => torrent.Id == metered.Id).PausedByMetered.Should().BeTrue();

        await service.StartAsync();

        await EngineTestHost.WaitForAsync(service, blocked.Id, info => info.Status == TorrentStatus.Downloading);
        service.EntryOf(blocked.Id)!.PausedByBlock.Should().BeFalse("the first start clears the block set");
        service.EntryOf(metered.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        storage.Load().Single(torrent => torrent.Id == blocked.Id).PausedByBlock.Should().BeFalse();
    }

    [Fact]
    public async Task TheService_AfterARestartWhileBlocked_TorrentsSavedOutsideTheBlockSetShowBlockedByVpn() {
        // Saved by a session that ended protected; at startup the VPN isn't connected yet.
        var storage = _host.CreateStorage();
        var running = await TestTorrents.CreateAsync(_host.Sources, "Running", ("r.bin", 20_000));
        var paused = await TestTorrents.CreateAsync(_host.Sources, "Paused", ("p.bin", 20_000));
        storage.Save([
            new StoredTorrent {
                Id = running.Id, Source = storage.StoreTorrentFile(running.Id, running.Metadata),
                SaveFolder = running.SeedFolder,
            },
            new StoredTorrent {
                Id = paused.Id, Source = storage.StoreTorrentFile(paused.Id, paused.Metadata),
                SaveFolder = paused.SeedFolder, UserPaused = true,
            },
        ]);
        _host.BindAddress.SetBlocked();
        var service = _host.CreateService(storage: storage, start: false);

        await service.RestoreAsync();

        service.GetInfo(running.Id)!.Status.Should().Be(TorrentStatus.BlockedByVpn, "the user paused nothing");
        service.GetInfo(paused.Id)!.Status.Should().Be(TorrentStatus.Paused);
        service.EntryOf(running.Id)!.Manager.State.Should().Be(TorrentState.Stopped);

        _host.BindAddress.SetBound(IPAddress.Loopback, null);
        await service.StartAsync();

        await EngineTestHost.WaitForAsync(service, running.Id, info => info.Status == TorrentStatus.Seeding);
        service.GetInfo(paused.Id)!.Status.Should().Be(TorrentStatus.Paused);
        storage.Load().Single(torrent => torrent.Id == running.Id).PausedByBlock.Should().BeFalse();
    }

    [Fact]
    public async Task TheService_RestoreAlone_StartsNothing() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Waiting", ("w.bin", 20_000));
        storage.Save([
            new StoredTorrent {
                Id = torrent.Id, Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
                SaveFolder = torrent.SeedFolder,
            },
        ]);
        var service = _host.CreateService(storage: storage, start: false);

        await service.RestoreAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);

        service.EntryOf(torrent.Id)!.Manager.State.Should().Be(TorrentState.Stopped);
        service.IsStarted.Should().BeFalse();

        await service.StartAsync();

        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
    }

    [Fact]
    public async Task TheService_ARestoredTorrentThatNoLongerFits_IsHeldWithTheError() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Grown", ("g.bin", 40_000));
        storage.Save([
            new StoredTorrent {
                Id = torrent.Id, Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
                SaveFolder = _host.Downloads,
            },
        ]);
        _host.FreeSpace.BytesFree = 1_000;
        var service = await _host.RestoreServiceAsync(storage);

        var info = service.GetInfo(torrent.Id)!;
        info.Status.Should().Be(TorrentStatus.Error);
        info.ErrorText.Should().StartWith("Not enough disk space: needs ");
        _host.Failed.Should().ContainSingle().Which.Id.Should().Be(torrent.Id);
        storage.Load().Single().NoSpaceError.Should().Be(info.ErrorText);
    }

    [Fact]
    public async Task TheService_RatioAndSeedingTimeSurviveARestart() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Shared", ("s.bin", 40_000));
        storage.Save([
            new StoredTorrent {
                Id = torrent.Id, Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
                SaveFolder = torrent.SeedFolder, UploadedBytes = 100_000, DownloadedBytes = 40_000, SeedingSeconds = 3_600,
            },
        ]);
        var service = await _host.RestoreServiceAsync(storage);
        var info = await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);

        info.Ratio.Should().Be(2.5);
        await service.SaveAsync();
        _host.Time.Advance(TimeSpan.FromMinutes(10));
        await _host.ShutDownAsync(service);

        var saved = storage.Load().Single();
        saved.UploadedBytes.Should().BeGreaterThanOrEqualTo(100_000);
        saved.DownloadedBytes.Should().Be(40_000, "nothing was downloaded this session");
        saved.SeedingSeconds.Should().Be(3_600 + 600);
        _host.Finished.Should().BeEmpty();
    }

    [Fact]
    public async Task TheService_RemovingATorrent_DeletesItsCopyAndCacheEntries() {
        var storage = _host.CreateStorage();
        var service = _host.CreateService(storage: storage);
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Removed", ("r.bin", 20_000));
        var other = await TestTorrents.CreateAsync(_host.Sources, "Kept", ("k.bin", 20_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await service.AddTorrentFileAsync(other.TorrentPath, other.SeedFolder);
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        var hashes = Torrent.Load(torrent.Metadata).InfoHashes;
        var cacheFiles = CacheFilesOf(storage, hashes);

        foreach (var path in cacheFiles.Where(path => !File.Exists(path))) {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, [1], TestContext.Current.CancellationToken);
        }

        await service.RemoveAsync(torrent.Id, deleteFiles: false);

        File.Exists(Path.Combine(storage.TorrentsFolder, torrent.Id + ".torrent")).Should().BeFalse();
        cacheFiles.Should().AllSatisfy(path => File.Exists(path).Should().BeFalse(path));
        File.Exists(Path.Combine(torrent.DataFolder, "r.bin")).Should().BeTrue("the downloaded files were kept");
        File.Exists(Path.Combine(storage.TorrentsFolder, other.Id + ".torrent")).Should().BeTrue();
        storage.Load().Select(stored => stored.Id).Should().Equal(other.Id);
    }

    [Fact]
    public async Task TheService_RemovingWithFilesAnotherProgramHolds_RemovesTheTorrentAndDeletesTheRest() {
        var storage = _host.CreateStorage();
        var service = _host.CreateService(storage: storage);
        var torrent = await TestTorrents.CreateAsync(
            _host.Sources, "Watched", ("video.bin", 40_000), ("notes.bin", 8_000));
        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);
        await EngineTestHost.WaitForAsync(service, torrent.Id, info => info.Status == TorrentStatus.Seeding);
        await EngineTestHost.WaitForFastResumeWriteAsync(service, torrent.Id);
        var video = Path.Combine(torrent.DataFolder, "video.bin");
        var notes = Path.Combine(torrent.DataFolder, "notes.bin");
        int left;

        // A player has the video open, without letting it be deleted.
        await using (await OpenWhenStoppedAsync(video)) {
            left = await service.RemoveAsync(torrent.Id, deleteFiles: true);
        }

        left.Should().Be(1);
        service.GetSnapshot().Should().BeEmpty("the torrent is gone, so there's nothing to retry in Ondine");
        File.Exists(video).Should().BeTrue();
        File.Exists(notes).Should().BeFalse("the files nobody holds are deleted all the same");
        File.Exists(Path.Combine(storage.TorrentsFolder, torrent.Id + ".torrent")).Should().BeFalse();
        storage.Load().Should().BeEmpty();
    }

    [Fact]
    public async Task TheService_ATorrentThatFailsToRestore_IsKept_AndTheOthersRestore() {
        var storage = _host.CreateStorage();
        var first = await TestTorrents.CreateAsync(_host.Sources, "First", ("f.bin", 20_000));
        var broken = await TestTorrents.CreateAsync(_host.Sources, "Broken", ("b.bin", 20_000));
        var last = await TestTorrents.CreateAsync(_host.Sources, "Last", ("l.bin", 20_000));
        storage.Save([.. new[] { first, broken, last }.Select(torrent => new StoredTorrent {
            Id = torrent.Id,
            Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
            SaveFolder = torrent.SeedFolder,
            UploadedBytes = 1_234,
        })]);
        var service = _host.CreateService(storage: storage, start: false);

        // Something no filter foresaw, as MonoTorrent's own InvalidOperationException for a torrent named "..".
        service.Restoring = stored => stored.Id == broken.Id
            ? Task.FromException(new InvalidOperationException("The containing directory must be a subdirectory."))
            : Task.CompletedTask;
        await service.RestoreAsync();
        await service.StartAsync();

        service.GetSnapshot().Select(info => info.Id).Should().Equal(first.Id, last.Id);
        var saved = storage.Load();
        saved.Select(stored => stored.Id).Should().Equal(first.Id, last.Id, broken.Id);
        saved.Single(stored => stored.Id == broken.Id).UploadedBytes.Should().Be(1_234, "it's kept as it was");
        await _host.ShutDownAsync(service);

        var restarted = await _host.RestoreServiceAsync(storage);

        restarted.GetSnapshot().Select(info => info.Id).Should().BeEquivalentTo([first.Id, last.Id, broken.Id]);
    }

    [Fact]
    public async Task TheService_ATorrentCopyHeldOpenAtStartup_IsKeptForTheNextStart() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Scanned", ("s.bin", 20_000));
        var source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata);
        storage.Save([new StoredTorrent { Id = torrent.Id, Source = source, SaveFolder = torrent.SeedFolder }]);
        var service = _host.CreateService(storage: storage, start: false);

        // An antivirus scanner has the copy open for a moment.
        await using (new FileStream(storage.PathOf(source), FileMode.Open, FileAccess.Read, FileShare.None)) {
            await service.RestoreAsync();
        }

        await service.StartAsync();

        service.GetSnapshot().Should().BeEmpty();
        storage.Load().Select(stored => stored.Id).Should().Equal(torrent.Id);
        await _host.ShutDownAsync(service);

        var restarted = await _host.RestoreServiceAsync(storage);

        restarted.GetSnapshot().Select(info => info.Id).Should().Equal(torrent.Id);
    }

    [Fact]
    public async Task TheService_AddingATorrentThatCouldntBeRestored_ListsItOnce() {
        var storage = _host.CreateStorage();
        var torrent = await TestTorrents.CreateAsync(_host.Sources, "Again", ("a.bin", 20_000));
        storage.Save([new StoredTorrent {
            Id = torrent.Id,
            Source = storage.StoreTorrentFile(torrent.Id, torrent.Metadata),
            SaveFolder = torrent.SeedFolder,
        }]);
        var service = _host.CreateService(storage: storage, start: false);
        service.Restoring = _ => Task.FromException(new InvalidOperationException("Not now."));
        await service.RestoreAsync();
        await service.StartAsync();

        await service.AddTorrentFileAsync(torrent.TorrentPath, torrent.SeedFolder);

        storage.Load().Select(stored => stored.Id).Should().Equal(torrent.Id);
    }

    [Fact]
    public void Load_ATorrentCopyWhosePathIsntValid_IsSkippedInsteadOfFailingTheList() {
        var storage = _host.CreateStorage();
        storage.Save([
            new StoredTorrent {
                Id = "aa", Source = TorrentSource.FromFile("torrents\\a\0.torrent"), SaveFolder = @"C:\D",
            },
            new StoredTorrent { Id = "bb", Source = TorrentSource.FromMagnet(MagnetLink), SaveFolder = @"C:\D" },
        ]);

        storage.Load().Select(stored => stored.Id).Should().Equal("bb");
    }

    /// <summary>
    /// Opens <paramref name="path"/> the way a player does, letting others read it but not delete it, once the
    /// engine has let go of it.
    /// </summary>
    private static async Task<FileStream> OpenWhenStoppedAsync(string path) {
        using var cancellation = new CancellationTokenSource(EngineTestHost.WaitTimeout);

        while (true) {
            try {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            } catch (IOException) {
                await Task.Delay(10, cancellation.Token);
            }
        }
    }

    /// <summary>The files MonoTorrent keeps in the cache for a torrent with these hashes.</summary>
    private static string[] CacheFilesOf(TorrentStorageService storage, InfoHashes hashes) {
        var hex = hashes.V1OrV2.ToHex();
        return [
            Path.Combine(storage.CacheDirectory, "metadata", hex + ".torrent"),
            Path.Combine(storage.CacheDirectory, "fastresume", hex + ".fresume"),
        ];
    }

    private static StoredTorrent Stored(TransferTotals totals, DateTimeOffset now) {
        var (uploaded, downloaded, seedingTime) = totals.Peek(0, 0, now);
        return new StoredTorrent {
            Id = "dd44",
            Source = TorrentSource.FromMagnet(MagnetLink),
            SaveFolder = @"C:\D",
            UploadedBytes = uploaded,
            DownloadedBytes = downloaded,
            SeedingSeconds = (long)seedingTime.TotalSeconds,
        };
    }
}
