using AwesomeAssertions;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Tests.Localization;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Changing the interface language in Settings: the main window is rebuilt in the new language and direction, on
/// the same torrents and with the same filter, and the old one is gone without leaving a handler behind.
/// </summary>
public sealed class LanguageRebuildTests: IDisposable {
    private readonly MainWindowFixture _fixture = new(new AppSettings {
        View = new ViewSettings { Filter = ListFilter.Downloading },
    });

    public LanguageRebuildTests() => _fixture.Service.Snapshot = [
        Torrents.Make("a"),
        Torrents.Make("b"),
        Torrents.Make("c"),
        Torrents.Make("seeding", Oire.Ondine.Engine.TorrentStatus.Seeding, isComplete: true),
    ];

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public Task Hebrew_RebuildsTheWindowRightToLeft_OnTheSameTorrentsAndFilter_AndEnglishBringsItBack() => Gui.Run(async () => {
        using var language = new InterfaceLanguageScope();
        var host = _fixture.CreateHost();
        var applier = _fixture.Applier!;
        var old = host.Create();
        old.Show();
        old.TorrentList.Choose("b", ["b", "c"]);
        var handlers = _fixture.HandlerCount;
        MainWindow? hebrew = null;
        MainWindow? english = null;

        try {
            var result = await applier.ApplyAsync(_fixture.Settings.Service.Current with {
                General = _fixture.Settings.Service.Current.General with { Language = "he" },
            });
            result.LanguageChanged.Should().BeTrue();

            hebrew = applier.ApplyLanguage("he");
            await Gui.WaitUntil(() => old.IsDestroyed);

            hebrew.Should().NotBeNull().And.NotBeSameAs(old);
            host.Current.Should().BeSameAs(hebrew);
            hebrew!.LayoutDirection.Should().Be(LayoutDirection.RightToLeft);
            hebrew.IsShown.Should().BeTrue();
            hebrew.TorrentList.Model.Filter.Should().Be(ListFilter.Downloading);
            hebrew.TorrentList.Model.Rows.Select(static row => row.Id).Should().Equal("a", "b", "c");
            hebrew.TorrentList.FocusedTorrent!.Id.Should().Be("b");
            hebrew.TorrentList.SelectedTorrents.Select(static torrent => torrent.Id).Should().Equal("b", "c");
            hebrew.Announcer.LastMessage.Should().NotBeNullOrEmpty("the new window says the language changed");
            _fixture.HandlerCount.Should().Be(handlers, "only the new window's handlers are left");

            english = applier.ApplyLanguage("en");
            await Gui.WaitUntil(() => hebrew.IsDestroyed);

            english!.LayoutDirection.Should().Be(LayoutDirection.LeftToRight);
            english.TorrentList.FocusedTorrent!.Id.Should().Be("b");
            english.Announcer.LastMessage.Should().Be("Language changed");
            host.Current.Should().BeSameAs(english);
        } finally {
            (english ?? hebrew ?? old).Dispose();
        }

        await Gui.WaitUntil(() => host.Current is null);
        _fixture.HandlerCount.Should().Be(0);
    });

    [Fact]
    public Task AfterARebuild_ATorrentFinishing_RaisesNoError() => Gui.Run(async () => {
        using var language = new InterfaceLanguageScope();
        var host = _fixture.CreateHost();
        var old = host.Create();
        old.TorrentList.StopUpdating();
        var rebuilt = _fixture.Applier!.ApplyLanguage("he")!;

        try {
            await Gui.WaitUntil(() => old.IsDestroyed);
            rebuilt.TorrentList.StopUpdating();

            // From a thread-pool thread, as the engine raises it; the old window's handler would touch a dead window.
            _fixture.Service.Snapshot = [.. _fixture.Service.Snapshot.Select(static torrent =>
                torrent.Id == "a" ? torrent with { Status = Oire.Ondine.Engine.TorrentStatus.Seeding } : torrent)];
            await Task.Run(() => _fixture.Service.RaiseFinished(_fixture.Service.Snapshot[0]));
            await Gui.WaitUntil(() => rebuilt.TorrentList.Model.All[0].Status == Oire.Ondine.Engine.TorrentStatus.Seeding);

            host.Current.Should().BeSameAs(rebuilt);
            Gui.TakeUnhandled().Should().BeEmpty();
        } finally {
            rebuilt.Dispose();
        }

        await Gui.WaitUntil(() => rebuilt.IsDestroyed);
    });

    [Fact]
    public Task ApplyWithANewLanguage_ClosesSettings_ThenRebuildsTheWindow() => Gui.Run(async () => {
        using var language = new InterfaceLanguageScope();
        var host = _fixture.CreateHost();
        var old = host.Create();
        old.TorrentList.StopUpdating();
        int? closedWith = null;
        old.ShowModalDialog = dialog => {
            if (dialog is not SettingsDialog settings) {
                return dialog.ShowModal();
            }

            settings.General.Language.Selection = 5;
            // Apply, once the dialog's own loop runs: a posted call can come before it starts, when no loop would see
            // it close the dialog.
            Application.Post(async () => {
                await Gui.WaitUntil(() => settings.IsModal);
                await settings.ApplyAsync();
            });
            Gui.EndModalLater(settings, StandardId.Close);
            closedWith = settings.ShowModal();
            return closedWith.Value;
        };
        MainWindow? rebuilt = null;

        try {
            old.ShowSettings();

            closedWith.Should().Be(StandardId.Ok, "Apply with a new language closes the dialog");
            _fixture.Settings.ReadBack().General.Language.Should().Be("he");
            await Gui.WaitUntil(() => old.IsDestroyed && host.Current is not null);

            rebuilt = host.Current;
            rebuilt.Should().NotBeSameAs(old);
            rebuilt!.LayoutDirection.Should().Be(LayoutDirection.RightToLeft);
        } finally {
            (rebuilt ?? old).Dispose();
        }

        await Gui.WaitUntil(() => host.Current is null);
    });
}
