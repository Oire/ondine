using System.Text.Json;
using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Engine.Binding;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Tests.Engine;
using Oire.Ondine.Tests.KillSwitch;
using Oire.Ondine.Ui;
using Oire.Ondine.Utils;
using Serilog.Events;

namespace Oire.Ondine.Tests.Services;

/// <summary><see cref="SettingsService"/> on a <c>settings.json</c> in a temporary folder.</summary>
public sealed class SettingsServiceTests: IDisposable {
    private readonly string _root = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
    private readonly (Serilog.ILogger Logger, CollectingSink Sink) _log = CollectingSink.CreateLogger();

    public SettingsServiceTests() => Directory.CreateDirectory(_root);

    private string FilePath => Path.Combine(_root, "settings.json");

    public void Dispose() {
        if (Directory.Exists(_root)) {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Defaults_AreThoseOfThePlan() {
        var settings = new AppSettings();

        settings.General.Language.Should().Be("System");
        settings.General.StartWithWindows.Should().BeFalse();
        settings.General.CloseToTray.Should().BeFalse();
        settings.General.DownloadFolder.Should().Be(KnownFolders.Downloads());
        settings.General.AskBeforeAdding.Should().BeFalse();
        settings.General.ReserveDiskSpace.Should().BeTrue();
        settings.General.ShowHideHotkey.Should().Be("Ctrl+Alt+Shift+O");
        settings.General.CheckForUpdatesOnStartup.Should().BeTrue();
        settings.Connection.Should().BeEquivalentTo(new {
            Port = 0,
            MaxConnections = 200,
            DownloadLimitKBps = 0,
            UploadLimitKBps = 0,
            MaxActiveDownloads = 0,
            MaxActiveSeeds = 0,
            PauseOnMetered = true,
            SeedingGoal = new { Kind = SeedingGoalKind.Never, Ratio = 2.0, Hours = 24.0 },
        });
        settings.Vpn.Should().BeEquivalentTo(new {
            Enabled = false,
            AdapterName = (string?)null,
            AdapterId = (string?)null,
            AutoResume = false,
            FirstRunPromptShown = false,
        });
        settings.Notifications.Should().BeEquivalentTo(new {
            Finished = true,
            VpnLost = true,
            VpnBack = true,
            Errors = true,
            Metered = true,
            Toasts = true,
            Sounds = true,
        });
        settings.View.Columns.Should().Equal(
            ColumnId.Name, ColumnId.Status, ColumnId.Progress, ColumnId.Size, ColumnId.DownloadSpeed,
            ColumnId.UploadSpeed, ColumnId.Seeds, ColumnId.Peers, ColumnId.TimeLeft, ColumnId.Ratio);
        settings.View.SortBy.Should().BeNull();
        settings.View.SortDirection.Should().Be(SortDirection.Ascending);
        settings.View.Filter.Should().Be(ListFilter.All);
    }

    [Fact]
    public void DownloadFolder_IsAFullPath() {
        Path.IsPathFullyQualified(KnownFolders.Downloads()).Should().BeTrue();
        KnownFolders.DownloadsUnder(@"C:\Users\Someone").Should().Be(@"C:\Users\Someone\Downloads");
    }

    [Fact]
    public void FilePath_IsTheDataFolderFileUnlessOverridden() {
        new SettingsService().FilePath.Should().Be(Oire.Ondine.Utils.Constants.App.SettingsFile);
        CreateService().FilePath.Should().Be(FilePath);
    }

    [Fact]
    public void Load_WithNoFile_GivesTheDefaultsAndWritesThem() {
        // A first start: nothing to fail closed for.
        var service = CreateService();

        var settings = service.Load();

        settings.Should().BeEquivalentTo(new AppSettings());
        File.Exists(FilePath).Should().BeTrue();
        service.ReadFailed.Should().BeFalse();
        CreateService().Load().Should().BeEquivalentTo(new AppSettings());
    }

    [Fact]
    public void Load_InAFolderThatDoesNotExistYet_CreatesIt() {
        var service = new SettingsService(_log.Logger) { OverrideFilePath = Path.Combine(_root, "new", "settings.json") };

        service.Load();

        File.Exists(service.FilePath).Should().BeTrue();
    }

    [Fact]
    public void Update_ThenLoad_RoundTripsEverySection() {
        var changed = new AppSettings {
            General = new GeneralSettings {
                Language = "he",
                StartWithWindows = true,
                CloseToTray = true,
                DownloadFolder = @"D:\Torrents",
                AskBeforeAdding = true,
                ReserveDiskSpace = false,
                ShowHideHotkey = "",
                CheckForUpdatesOnStartup = false,
            },
            Connection = new ConnectionSettings {
                Port = 51413,
                MaxConnections = 50,
                DownloadLimitKBps = 500,
                UploadLimitKBps = 100,
                MaxActiveDownloads = 2,
                MaxActiveSeeds = 3,
                PauseOnMetered = false,
                SeedingGoal = new SeedingGoalSettings { Kind = SeedingGoalKind.SeedingTime, Ratio = 1.5, Hours = 12 },
            },
            Vpn = new VpnSettings {
                Enabled = true,
                AdapterName = "WireGuard Tunnel",
                AdapterId = "{1234}",
                AutoResume = true,
                FirstRunPromptShown = true,
            },
            Notifications = new NotificationSettings {
                Finished = false,
                VpnLost = false,
                VpnBack = false,
                Errors = false,
                Metered = false,
                Toasts = false,
                Sounds = false,
            },
            View = new ViewSettings {
                Columns = [ColumnId.Name, ColumnId.Ratio, ColumnId.Status],
                SortBy = ColumnId.Size,
                SortDirection = SortDirection.Descending,
                Filter = ListFilter.Seeding,
            },
        };

        CreateService().Update(changed).Should().BeTrue();
        var loaded = CreateService().Load();

        loaded.Should().BeEquivalentTo(changed, options => options.WithStrictOrdering());
    }

    [Fact]
    public void Update_PutsTheSettingsInForce() {
        var service = CreateService();
        var before = service.Load();
        var after = before with { Vpn = before.Vpn with { Enabled = true } };

        service.Update(after).Should().BeTrue();

        service.Current.Should().Be(after);
        CreateService().Load().Should().BeEquivalentTo(after);
    }

    [Fact]
    public void Save_WritesEnumsAsTheirNamesInCamelCase() {
        var service = CreateService();
        service.Update(new AppSettings {
            View = new ViewSettings { SortBy = ColumnId.TimeLeft, SortDirection = SortDirection.Descending },
        });

        var text = File.ReadAllText(FilePath);
        var root = JsonElement.Parse(text);

        text.Should().Contain("\"kind\": \"Never\"");
        root.GetProperty("view").GetProperty("sortBy").GetString().Should().Be("TimeLeft");
        root.GetProperty("view").GetProperty("sortDirection").GetString().Should().Be("Descending");
        root.GetProperty("view").GetProperty("filter").GetString().Should().Be("All");
        root.GetProperty("view").GetProperty("columns").EnumerateArray().Select(column => column.GetString())
            .Should().Equal("Name", "Status", "Progress", "Size", "DownloadSpeed", "UploadSpeed", "Seeds", "Peers",
                "TimeLeft", "Ratio");
        root.GetProperty("general").GetProperty("showHideHotkey").GetString().Should().Be("Ctrl+Alt+Shift+O");
        root.GetProperty("connection").GetProperty("downloadLimitKBps").GetInt32().Should().Be(0);
        root.GetProperty("vpn").GetProperty("adapterName").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("notifications").GetProperty("metered").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void Save_WritesTheHotkeyAndFolderNamesAsTheyAre() {
        const string folder = @"C:\Users\Андрій\Завантаження";
        var service = CreateService();
        service.Update(new AppSettings { General = new GeneralSettings { DownloadFolder = folder } });

        var text = File.ReadAllText(FilePath);

        text.Should().Contain("\"showHideHotkey\": \"Ctrl+Alt+Shift+O\"");
        text.Should().Contain(@"Андрій\\Завантаження");
        CreateService().Load().General.DownloadFolder.Should().Be(folder);
    }

    [Fact]
    public void Load_ADamagedFile_IsKeptAsBakAndReplacedByTheDefaultsWithVpnProtectionOn() {
        const string damaged = "{ \"general\": { \"closeToTray\": tru";
        File.WriteAllText(FilePath, damaged);
        var service = CreateService();

        var settings = service.Load();

        settings.Should().BeEquivalentTo(SettingsService.FailClosedDefaults());
        settings.Vpn.Enabled.Should().BeTrue("the damaged file may have had it on");
        service.ReadFailed.Should().BeTrue();
        File.ReadAllText(FilePath + ".bak").Should().Be(damaged);
        var next = CreateService();
        next.Load().Should().BeEquivalentTo(SettingsService.FailClosedDefaults());
        next.ReadFailed.Should().BeFalse("the file written in its place is whole");
        _log.Sink.Events.Should().Contain(logged => logged.Level == LogEventLevel.Error);
        service.Save().Should().BeTrue("the damaged file was set aside, so saving goes on");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{ \"general\": 5 }")]
    [InlineData("{ \"connection\": { \"seedingGoal\": { \"kind\": \"Forever\" } } }")]
    public void Load_AFileThatIsNotSettings_CountsAsDamaged(string contents) {
        File.WriteAllText(FilePath, contents);

        var service = CreateService();
        service.Load().Should().BeEquivalentTo(SettingsService.FailClosedDefaults());
        service.ReadFailed.Should().BeTrue();

        File.ReadAllText(FilePath + ".bak").Should().Be(contents);
    }

    [Fact]
    public void Load_MissingProperties_TakeTheirDefaults() {
        File.WriteAllText(FilePath, """
            {
              "general": { "closeToTray": true },
              "connection": { "port": 6881, "seedingGoal": { "kind": "Ratio" } }
            }
            """);

        var settings = CreateService().Load();

        settings.Should().BeEquivalentTo(new AppSettings {
            General = new GeneralSettings { CloseToTray = true },
            Connection = new ConnectionSettings {
                Port = 6881,
                SeedingGoal = new SeedingGoalSettings { Kind = SeedingGoalKind.Ratio },
            },
        });
        File.Exists(FilePath + ".bak").Should().BeFalse();
    }

    [Fact]
    public void Load_UnknownProperties_AreIgnored() {
        File.WriteAllText(FilePath, """
            {
              // Written by a later version.
              "general": { "closeToTray": true, "theme": "Dark" },
              "proxy": { "kind": "Socks5" },
              "view": { "filter": "WithErrors", },
            }
            """);

        var settings = CreateService().Load();

        settings.General.CloseToTray.Should().BeTrue();
        settings.View.Filter.Should().Be(ListFilter.WithErrors);
        File.Exists(FilePath + ".bak").Should().BeFalse();
    }

    [Fact]
    public void Load_NullsAndOutOfRangeValues_ArePutBackToTheirDefaults() {
        File.WriteAllText(FilePath, """
            {
              "general": { "language": null, "downloadFolder": " ", "showHideHotkey": null },
              "connection": { "port": 70000, "maxConnections": 0, "downloadLimitKBps": -1, "uploadLimitKBps": -5,
                              "maxActiveDownloads": -1, "maxActiveSeeds": -2,
                              "seedingGoal": { "kind": 7, "ratio": -1, "hours": 0 } },
              "vpn": null,
              "notifications": null,
              "view": { "columns": ["Ratio", "Ratio", 42, "Size"], "sortBy": 99, "sortDirection": 3, "filter": 9 }
            }
            """);

        var settings = CreateService().Load();

        settings.General.Should().BeEquivalentTo(new GeneralSettings { ShowHideHotkey = "" });
        settings.Connection.Should().BeEquivalentTo(new ConnectionSettings());
        settings.Vpn.Should().BeEquivalentTo(new VpnSettings());
        settings.Notifications.Should().BeEquivalentTo(new NotificationSettings());
        settings.View.Columns.Should().Equal(ColumnId.Name, ColumnId.Ratio, ColumnId.Size);
        settings.View.SortBy.Should().BeNull();
        settings.View.SortDirection.Should().Be(SortDirection.Ascending);
        settings.View.Filter.Should().Be(ListFilter.All);
        _log.Sink.Events.Should().Contain(logged => logged.Level == LogEventLevel.Warning);
    }

    [Theory]
    [InlineData(1e12, 2.0)]
    [InlineData(0.5, 1000.0)]
    [InlineData(Double.PositiveInfinity, 0.01)]
    public void Load_ASeedingGoalOutsideTheSettingsPagesRange_IsPutBackToItsDefault(double hours, double ratio) {
        var settings = SettingsService.Normalize(new AppSettings {
            Connection = new ConnectionSettings {
                SeedingGoal = new SeedingGoalSettings {
                    Kind = SeedingGoalKind.SeedingTime,
                    Hours = hours,
                    Ratio = ratio,
                },
            },
        });

        settings.Connection.SeedingGoal.Hours.Should().Be(24);
        settings.Connection.SeedingGoal.Ratio.Should().Be(2);
        var map = () => SettingsMapper.ToSeedingGoal(settings.Connection);
        map.Should().NotThrow("a huge number of hours would stop Ondine from starting");
    }

    [Fact]
    public void Load_NullSections_TakeTheirDefaults() {
        File.WriteAllText(FilePath, """
            { "general": null, "connection": { "seedingGoal": null }, "view": { "columns": null } }
            """);

        var settings = CreateService().Load();

        settings.Should().BeEquivalentTo(new AppSettings());
    }

    [Fact]
    public void Save_WhenTheFolderCannotBeWritten_ReturnsFalseAndKeepsTheFile() {
        var service = CreateService();
        service.Load();
        var before = File.ReadAllText(FilePath);

        using (FolderWriteDenial.Apply(_root)) {
            service.Update(service.Current with { General = service.Current.General with { CloseToTray = true } })
                .Should().BeFalse();
            service.Save().Should().BeFalse();
        }

        File.ReadAllText(FilePath).Should().Be(before);
        Directory.GetFiles(_root, "*.tmp").Should().BeEmpty();
        service.Current.General.CloseToTray.Should().BeTrue("the settings stay in force though they weren't saved");
        _log.Sink.Events.Should().Contain(logged => logged.Level == LogEventLevel.Error);
    }

    [Fact]
    public void Load_AFileThatCannotBeRead_GivesTheDefaultsWithVpnProtectionOn_AndIsNeverOverwritten() {
        const string contents = "{ \"general\": { \"closeToTray\": true } }";
        File.WriteAllText(FilePath, contents);
        var service = CreateService();

        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None)) {
            service.Load().Should().BeEquivalentTo(SettingsService.FailClosedDefaults());
        }

        service.ReadFailed.Should().BeTrue();
        service.Current.Vpn.Enabled.Should().BeTrue("the file it couldn't read may have had it on");

        service.Save().Should().BeFalse();
        File.ReadAllText(FilePath).Should().Be(contents);
        File.Exists(FilePath + ".bak").Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsThatWerentRead_StartNoTorrent_UntilTheUserChooses(bool damaged) {
        // The user had VPN protection on; the file is damaged, or held open by a scanner, at startup.
        File.WriteAllText(FilePath, damaged ? "{ \"vpn\": { \"enabled\": tr" : "{ \"vpn\": { \"enabled\": true } }");
        var service = CreateService();
        AppSettings settings;
        using (damaged ? null : new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None)) {
            settings = service.Load();
        }

        // As Program builds them from the settings.
        var engine = new RecordingEngineControl(settings.Vpn.Enabled);
        var network = new FakeNetworkSource();
        network.Set(FakeNetworkSource.Adapter("Ethernet", "192.168.1.10"));
        await using var killSwitch = new KillSwitchService(network, engine,
            SettingsMapper.ToKillSwitchOptions(settings.Vpn), interval: Timeout.InfiniteTimeSpan);
        await killSwitch.StartWatchingAsync();

        engine.Calls.Should().NotContain("Start", "no torrent starts on the regular connection");
        engine.BindAddress.Mode.Should().Be(BindMode.Blocked);
        killSwitch.State.Should().Be(KillSwitchState.Blocked);
        killSwitch.Reason.Should().Be("No VPN adapter is chosen");
    }

    private SettingsService CreateService() => new(_log.Logger) { OverrideFilePath = FilePath };
}
