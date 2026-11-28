using AwesomeAssertions;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// The main window's side of updates: Help, then Check for updates, the quiet check, the Update available dialog,
/// closing Ondine once the installer started, and what's said when there's no update.
/// </summary>
public sealed class MainWindowUpdateTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    /// <summary>Builds and shows a window, runs <paramref name="body"/>, then destroys the window.</summary>
    private Task WithWindow(Func<MainWindow, Task> body, bool show = true) => Gui.Run(async () => {
        var window = _fixture.Create();
        try {
            window.TorrentList.StopUpdating();
            if (show) {
                window.Show();
            }

            await body(window);
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    /// <summary>The versions of the Update available dialogs shown, each closed with Later.</summary>
    private static List<string> CaptureUpdates(MainWindow window) {
        List<string> shown = [];
        window.ShowModalDialog = dialog => {
            var update = dialog.Should().BeOfType<UpdateDialog>().Subject;
            shown.Add(update.MessageText.Label);
            return update.LaterButton.Id;
        };
        return shown;
    }

    private static MenuItem CheckForUpdatesItem(MainWindow window) =>
        window.MenuItemsOf("Help").Single(static item => item.Label == "Check for &updates...");

    [Fact]
    public Task CheckForUpdates_IsEnabled_AndChecksAsAskedByTheUser() => WithWindow(async window => {
        var item = CheckForUpdatesItem(window);
        item.Enabled.Should().BeTrue();

        // Through wxWidgets' own handling of the menu command.
        WindowMessages.ChooseMenuItem(window.NativeHandle, item.Id);
        await Gui.WaitUntil(() => _fixture.Updates.Checks.Count > 0);

        _fixture.Updates.Checks.Should().Equal(true);
    });

    [Fact]
    public Task AnUpdateTheUserAskedAbout_OpensTheDialog() => WithWindow(async window => {
        _fixture.Updates.Found = FakeUpdateService.Sample;
        var shown = CaptureUpdates(window);

        await window.CheckForUpdatesAsync(userAsked: true);

        shown.Should().Equal("Ondine 1.1.0.4 is available. You have version "
            + AboutInfo.VersionOf(typeof(MainWindow).Assembly) + ".");
        window.IsDestroyed.Should().BeFalse("Later leaves Ondine running");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task NoUpdate_OpensNoDialog(bool userAsked) => WithWindow(async window => {
        var shown = CaptureUpdates(window);

        await window.CheckForUpdatesAsync(userAsked);

        shown.Should().BeEmpty();
        _fixture.Updates.Checks.Should().Equal(userAsked);
    });

    [Fact]
    public Task TheQuietCheck_OpensTheDialog_WhenTheWindowIsFree() => WithWindow(async window => {
        _fixture.Updates.Found = FakeUpdateService.Sample;
        var shown = CaptureUpdates(window);

        await window.CheckForUpdatesAsync(userAsked: false);
        await Gui.WaitUntil(() => shown.Count > 0);

        shown.Should().ContainSingle();
        window.PendingUpdate.Should().BeNull();
    });

    [Fact]
    public Task TheQuietCheck_WaitsForTheDialogOpenNow_ThenOpensItsOwn() => WithWindow(async window => {
        List<string> shown = [];
        window.ShowModalDialog = dialog => {
            if (dialog is UpdateDialog update) {
                shown.Add("update");
                return update.LaterButton.Id;
            }

            // The quiet check's result arrives while the Columns dialog is open.
            window.OfferUpdate(FakeUpdateService.Sample);
            window.PendingUpdate.Should().Be(FakeUpdateService.Sample);
            shown.Add("columns");
            return StandardId.Cancel;
        };

        window.ChooseColumns();
        await Gui.WaitUntil(() => shown.Count == 2);

        shown.Should().Equal("columns", "update");
        window.PendingUpdate.Should().BeNull();
    });

    [Fact]
    public Task TheQuietCheck_KeepsTheUpdate_WhileTheWindowIsHidden() => WithWindow(async window => {
        var shown = CaptureUpdates(window);

        window.OfferUpdate(FakeUpdateService.Sample);
        await Task.Delay(200);

        shown.Should().BeEmpty("a hidden window opens no dialog");
        window.PendingUpdate.Should().Be(FakeUpdateService.Sample);
    }, show: false);

    [Fact]
    public Task WhenTheInstallerStarts_OndineExits_ThroughTheNormalPath() => Gui.Run(async () => {
        var window = _fixture.Create();
        window.TorrentList.StopUpdating();
        window.Show();
        var exiting = 0;
        window.Exiting += (_, _) => exiting++;
        window.ShowModalDialog = dialog => {
            var update = dialog.Should().BeOfType<UpdateDialog>().Subject;

            // The fake's install is done at once, so Install now finishes before this returns.
            _ = update.InstallAsync();
            update.InstallerStarted.Should().BeTrue();
            return update.InstallButton.Id;
        };

        try {
            window.ShowUpdate(FakeUpdateService.Sample);
            await Gui.WaitUntil(() => window.IsDestroyed);
        } finally {
            if (!window.IsDestroyed) {
                window.Dispose();
            }
        }

        exiting.Should().Be(1, "the window closed as File, then Exit closes it, which saves the torrents");
        _fixture.Updates.Installs.Should().Equal(FakeUpdateService.Sample);
        _fixture.HandlerCount.Should().Be(0);
    });

    [Fact]
    public Task Later_LeavesOndineRunning() => WithWindow(window => {
        var exiting = 0;
        window.Exiting += (_, _) => exiting++;
        CaptureUpdates(window);

        window.ShowUpdate(FakeUpdateService.Sample);

        exiting.Should().Be(0);
        window.IsDestroyed.Should().BeFalse();
        _fixture.Updates.Installs.Should().BeEmpty();
        return Task.CompletedTask;
    });

    [Fact]
    public Task UpToDate_IsShownInABox_ThenAnnounced() => WithWindow(window => {
        List<ShownMessage> shown = [];
        window.ShowModalDialog = dialog => {
            var box = dialog.Should().BeOfType<MessageDialog>().Subject;
            shown.Add(new ShownMessage(box.Message, box.MessageDialogStyle));
            window.Announcer.LastMessage.Should().BeNull("the announcement comes after the box");
            return StandardId.Ok;
        };

        window.ShowUpToDate();

        shown.Should().ContainSingle().Which.Message.Should().Be("Ondine is up to date.");
        shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconInformation);
        window.Announcer.LastMessage.Should().Be("Ondine is up to date.");
        return Task.CompletedTask;
    });

    [Fact]
    public Task AFailedCheck_IsShownInAnErrorBox() => WithWindow(window => {
        List<ShownMessage> shown = [];
        window.ShowModalDialog = dialog => {
            var box = dialog.Should().BeOfType<MessageDialog>().Subject;
            shown.Add(new ShownMessage(box.Message, box.MessageDialogStyle));
            return StandardId.Ok;
        };

        window.ShowUpdateCheckFailed();

        shown.Should().ContainSingle().Which.Message.Should().Be(
            "Ondine couldn't check for updates. Check your internet connection and try again later.");
        shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheReporter_ShowsItsResultsInTheCurrentWindow() => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var window = host.Create();
        window.TorrentList.StopUpdating();
        List<string> shown = [];
        window.ShowModalDialog = dialog => {
            shown.Add(dialog.Should().BeOfType<MessageDialog>().Subject.Message);
            return StandardId.Ok;
        };
        var reporter = new UpdateReporter(host);

        try {
            // From another thread, as a check's continuation may run.
            await Task.Run(reporter.ReportUpToDate);
            await Task.Run(reporter.ReportCheckFailed);
            await Gui.WaitUntil(() => shown.Count == 2);
        } finally {
            window.Dispose();
        }

        shown.Should().Equal("Ondine is up to date.",
            "Ondine couldn't check for updates. Check your internet connection and try again later.");
        await Gui.WaitUntil(() => window.IsDestroyed);
    });
}
