using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Services;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Tests.KillSwitch;
using Oire.Ondine.Tests.Localization;
using Oire.Ondine.Ui;
using Oire.Ondine.Ui.SettingsPages;
using Oire.Ondine.Utils;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Every window Ondine shows, each tab of a window with tabs on its own, built over fakes with sample torrents, so
/// the coverage tests (mnemonics, labels, direction, layout and screenshots) check them all. A new window joins
/// <see cref="Entries"/>; <see cref="MnemonicTests"/> fails until it does.
/// </summary>
/// <remarks>
/// The message boxes of <see cref="RemoveConfirmation"/> and <see cref="FirstRunPrompt"/>, and the native About box,
/// aren't classes of Ondine's own; their own tests check their text. Make and dispose a catalog on the GUI thread.
/// </remarks>
internal sealed class WindowCatalog: IDisposable {
    private const string Folder = @"C:\Users\Public\Downloads";

    private readonly List<TopLevelWindow> _built = [];

    /// <summary>The windows, by entry; <see cref="Names"/> lists their names for theories.</summary>
    public static IReadOnlyList<WindowEntry> Entries { get; } = [
        new("MainWindow", typeof(MainWindow), static catalog => catalog.MainWindow()),
        new("AddTorrentDialog", typeof(AddTorrentDialog), static catalog => new AddTorrentDialog(
            catalog.Parent,
            new AddPrompt(AddRequest.TorrentFile(@"C:\Users\Public\fedora.torrent"), "Fedora Workstation 41", [
                new(0, @"Fedora-Workstation-41\Fedora-Workstation-Live-x86_64-41.iso", 2_300L * 1024 * 1024),
                new(1, @"Fedora-Workstation-41\CHECKSUM", 1024),
                new(2, @"Fedora-Workstation-41\README.txt", 2048),
            ], 2, 3, Folder))),
        new("AddTorrentDialog-Magnet", typeof(AddTorrentDialog), static catalog => new AddTorrentDialog(
            catalog.Parent,
            new AddPrompt(AddRequest.Magnet("magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567"),
                "Ubuntu 24.04 Desktop", null, 1, 1, Folder))),
        new("DetailsDialog-General", typeof(DetailsDialog), static catalog => catalog.Details(0)),
        new("DetailsDialog-Files", typeof(DetailsDialog), static catalog => catalog.Details(1)),
        new("DetailsDialog-Peers", typeof(DetailsDialog), static catalog => catalog.Details(DetailsDialog.PeersPage)),
        new("SettingsDialog-General", typeof(SettingsDialog), static catalog => catalog.Settings(SettingsPage.General)),
        new("SettingsDialog-Connection", typeof(SettingsDialog),
            static catalog => catalog.Settings(SettingsPage.Connection)),
        new("SettingsDialog-Vpn", typeof(SettingsDialog), static catalog => catalog.Settings(SettingsPage.Vpn)),
        new("SettingsDialog-Notifications", typeof(SettingsDialog),
            static catalog => catalog.Settings(SettingsPage.Notifications)),
        new("ColumnsDialog", typeof(ColumnsDialog),
            static catalog => new ColumnsDialog(catalog.Parent, [ColumnId.Name, ColumnId.Status, ColumnId.Progress])),
        new("UpdateDialog", typeof(UpdateDialog), static catalog => catalog.Update(downloading: false)),
        new("UpdateDialog-Downloading", typeof(UpdateDialog), static catalog => catalog.Update(downloading: true)),
    ];

    /// <summary>Every entry's name, for a theory over the windows.</summary>
    public static TheoryData<string> Names() => new(Entries.Select(static entry => entry.Name));

    /// <summary>Every entry's name in each of <paramref name="languages"/>, for a theory over both.</summary>
    public static TheoryData<string, string> NamesIn(params string[] languages) {
        TheoryData<string, string> data = [];
        foreach (var language in languages) {
            foreach (var entry in Entries) {
                data.Add(language, entry.Name);
            }
        }

        return data;
    }

    /// <summary>The entry named <paramref name="name"/>.</summary>
    public static WindowEntry Entry(string name) => Entries.Single(entry => entry.Name == name);

    /// <summary>The fakes the windows are built over.</summary>
    public MainWindowFixture Fixture { get; } = new(new AppSettings {
        General = new GeneralSettings { DownloadFolder = Folder },
        Connection = new ConnectionSettings {
            SeedingGoal = new SeedingGoalSettings { Kind = SeedingGoalKind.Ratio, Ratio = 2 },
        },
        Vpn = new VpnSettings { Enabled = true, AdapterName = "WireGuard", AdapterId = "{WireGuard}" },
    });

    /// <summary>The hidden frame the dialogs belong to, as they belong to the main window.</summary>
    public Frame Parent { get; } = new(null, "Window catalog");

    /// <summary>
    /// Runs <paramref name="body"/> on the GUI thread with the window of entry <paramref name="name"/>, built in
    /// <paramref name="language"/> and, when <paramref name="show"/> is set, shown and laid out as the user first sees
    /// it. Afterwards the window is gone and the interface is in English again, whatever the body did.
    /// </summary>
    public static Task Run(string name, string language, bool show, Func<WindowEntry, TopLevelWindow, Task> body) =>
        Gui.Run(async () => {
            using var scope = new InterfaceLanguageScope();
            UseLanguage(language);
            var entry = Entry(name);
            var catalog = new WindowCatalog();
            try {
                var window = catalog.Build(entry);
                if (show) {
                    await ShowAsync(window);
                }

                await body(entry, window);
            } finally {
                await catalog.CloseAsync();
            }
        });

    /// <inheritdoc cref="Run(String, String, Boolean, Func{WindowEntry, TopLevelWindow, Task})"/>
    public static Task Run(string name, string language, bool show, Action<WindowEntry, TopLevelWindow> body) =>
        Run(name, language, show, (entry, window) => {
            body(entry, window);
            return Task.CompletedTask;
        });

    /// <summary>
    /// Puts the interface in <paramref name="language"/>, as Settings does, and makes sure its catalog is really
    /// there, so a test in that language doesn't pass in English without saying so.
    /// </summary>
    public static void UseLanguage(string language) {
        InterfaceLanguage.Apply(language).Should().Be(language);
        // As Program does, so sizes ("5.76 GB") are in the language too; InterfaceLanguageScope puts English back.
        EngineText.UseTranslator(Gettext._);
        if (language != LanguageList.English) {
            Translations.Current.Should().NotBeNull();
            Translations.Current!.IsLoaded(App.Name).Should()
                .BeTrue($"the {language} catalog is embedded in ondine.dll");
        }
    }

    /// <summary>Builds the window of <paramref name="entry"/>; <see cref="CloseAsync"/> destroys it.</summary>
    public TopLevelWindow Build(WindowEntry entry) {
        ArgumentNullException.ThrowIfNull(entry);
        var window = entry.Build(this);
        _built.Add(window);
        return window;
    }

    /// <summary>Shows <paramref name="window"/> in front, and lets it lay itself out and paint.</summary>
    public static async Task ShowAsync(TopLevelWindow window) {
        ArgumentNullException.ThrowIfNull(window);
        window.Show();
        window.Raise();
        await Gui.WaitUntil(() => window.IsShownOnScreen);

        // The size events and the first paint come through the event loop.
        await Task.Delay(200);
        window.Update();
    }

    /// <summary>Destroys every window built, and the parent, and waits until wxWidgets has.</summary>
    public async Task CloseAsync() {
        foreach (var window in _built.Where(static window => !window.IsDestroyed)) {
            // The main window's Dispose takes its handlers off the fakes too.
            if (window is IDisposable disposable) {
                disposable.Dispose();
            } else {
                window.Destroy();
            }
        }

        if (!Parent.IsDestroyed) {
            Parent.Destroy();
        }

        await Gui.WaitUntil(() => _built.All(static window => window.IsDestroyed) && Parent.IsDestroyed);
        Dispose();
    }

    public void Dispose() => Fixture.Dispose();

    private MainWindow MainWindow() {
        Fixture.Service.Snapshot = [
            Torrents.Make("ubuntu", name: "Ubuntu 24.04 Desktop (64-bit)", size: 5_900L * 1024 * 1024,
                progress: 0.42, downloadRate: 1_250_000, uploadRate: 64_000, ratio: 0.08,
                timeLeft: TimeSpan.FromMinutes(47)) with { SeedsConnected = 12, SeedsTotal = 340, PeersConnected = 4,
                PeersTotal = 57 },
            Torrents.Make("fedora", TorrentStatus.Seeding, "Fedora Workstation 41", 2_300L * 1024 * 1024, 1,
                isComplete: true, uploadRate: 220_000, ratio: 1.37),
            Torrents.Make("debian", TorrentStatus.Paused, "Debian 12.8 netinst", 650L * 1024 * 1024, 0.9),
            Torrents.Make("arch", TorrentStatus.Queued, "Arch Linux 2026.11.01", 1_200L * 1024 * 1024, 0),
            Torrents.Make("magnet", TorrentStatus.FetchingDetails, "", 0, 0),
        ];
        var window = Fixture.Create();
        window.TorrentList.StopUpdating();
        return window;
    }

    private DetailsDialog Details(int page) {
        const string id = "0123456789abcdef0123456789abcdef01234567";
        TorrentDetails details = new() {
            Id = id,
            Name = "Ubuntu 24.04 Desktop (64-bit)",
            SavePath = Folder,
            Size = 5_900L * 1024 * 1024,
            Added = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero),
            InfoHash = id,
            Comment = "Ubuntu CD releases.ubuntu.com",
            HasMetadata = true,
            Trackers = [
                new TrackerDetails("https://torrent.ubuntu.com/announce", TrackerStatus.Working),
                new TrackerDetails("udp://tracker.example.org:1337/announce", TrackerStatus.Offline, "Timed out"),
            ],
            Files = [
                new FileDetails("ubuntu-24.04-desktop-amd64.iso", 5_900L * 1024 * 1024, 0.42),
                new FileDetails(@"extras\SHA256SUMS", 1024, 1),
                new FileDetails(@"extras\README.diskdefines", 230, 0, IsSkipped: true),
            ],
        };
        PeerDetails[] peers = [
            new() {
                Address = "203.0.113.17:51413", Client = "qBittorrent 5.0.2", Direction = PeerDirection.Outgoing,
                Progress = 1, DownloadRate = 820_000, UploadRate = 0, IsSeed = true,
            },
            new() {
                Address = "[2001:db8::42]:6881", Client = "Transmission 4.0.6", Direction = PeerDirection.Incoming,
                Progress = 0.31, DownloadRate = 12_000, UploadRate = 48_000, IsSeed = false,
            },
        ];
        var dialog = new DetailsDialog(Parent, Fixture.Service, details, peers);
        dialog.Pages.SetSelection(page);
        return dialog;
    }

    /// <summary>Update available, as it opens, or while the installer downloads, 40 % of it there.</summary>
    private UpdateDialog Update(bool downloading) {
        var dialog = new UpdateDialog(Parent, Fixture.Updates, FakeUpdateService.Sample, "1.0.0.33");
        if (downloading) {
            dialog.ShowDownloading();
            dialog.ShowProgress(0.4);
        }

        return dialog;
    }

    private SettingsDialog Settings(SettingsPage page) {
        Fixture.Adapters.Clear();
        Fixture.Adapters.AddRange([
            FakeNetworkSource.Adapter("WireGuard", "10.66.66.2"),
            FakeNetworkSource.Adapter("Ethernet", "192.168.1.10"),
        ]);
        return new SettingsDialog(Parent, Fixture.Settings.Service.Current, Fixture.KillSwitch,
            () => [.. Fixture.Adapters], page);
    }
}
