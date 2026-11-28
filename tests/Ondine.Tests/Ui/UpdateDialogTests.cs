using AwesomeAssertions;
using Oire.Ondine.Services;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="UpdateDialog"/>: what it says, the labels and names screen readers read, the progress gauge and its
/// announcements, Install now, and Escape meaning Later.
/// </summary>
public sealed class UpdateDialogTests {
    private const string Installed = "1.0.0.33";

    /// <summary>How much of the installer has arrived, report by report.</summary>
    private static readonly double[] Fractions = [0.1, 0.24, 0.25, 0.3, 0.49, 0.8, 0.99, 1.0, 1.0];

    private readonly FakeUpdateService _updates = new();

    private UpdateDialog Create(Window parent, UpdateInfo? update = null) =>
        new(parent, _updates, update ?? FakeUpdateService.Sample, Installed);

    [Fact]
    public Task TheTitleAndMessage_SayWhichVersionIsAvailable() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        dialog.Title.Should().Be("Update available: Ondine 1.1.0.4", "a screen reader reads the title first");
        AccessibilityInfo.Of(dialog).Name.Should().Be("Update available: Ondine 1.1.0.4");
        dialog.MessageText.Label.Should().Be("Ondine 1.1.0.4 is available. You have version 1.0.0.33.");
        dialog.SizeText.Should().NotBeNull();
        dialog.SizeText!.Label.Should().Be("Download size: 10 MB");
    });

    [Fact]
    public Task WithNoSize_NoSizeIsShown() => Gui.WithFrame(frame => {
        using var dialog = Create(frame, FakeUpdateService.Sample with { Size = 0 });

        dialog.SizeText.Should().BeNull();
    });

    [Fact]
    public Task TheNotes_AreInAReadOnlyMultiLineField_NamedByTheLabelJustBeforeIt() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);
        var children = dialog.Children.ToList();

        children[children.IndexOf(dialog.NotesField) - 1].Should().BeOfType<StaticText>()
            .Which.Label.Should().Be("&Release notes:");
        var info = AccessibilityInfo.Of(dialog.NotesField);
        info.Name.Should().Be("Release notes:", info.ToString());
        info.Role.Should().Be(AccessibleRole.Text, info.ToString());
        dialog.NotesField.IsEditable.Should().BeFalse();
        dialog.NotesField.IsMultiLine.Should().BeTrue();
        dialog.NotesField.GetLineText(0).Should().Be("New");
        dialog.NotesField.GetLineText(2).Should().Be("- Faster starts");
    });

    [Fact]
    public Task WithNoNotes_TheFieldSaysSo() => Gui.WithFrame(frame => {
        using var dialog = Create(frame, FakeUpdateService.Sample with { ReleaseNotes = "" });

        dialog.NotesField.Value.Should().Be("There are no release notes for this version.");
    });

    [Fact]
    public Task TheButtons_AreInstallNowAndLater_WithMnemonics() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        dialog.InstallButton.Label.Should().Be("&Install now");
        dialog.LaterButton.Label.Should().Be("&Later");
        AccessibilityInfo.Of(dialog.InstallButton).Name.Should().Be("Install now");
        AccessibilityInfo.Of(dialog.LaterButton).Name.Should().Be("Later");
        dialog.InstallButton.IsEnabled.Should().BeTrue();
    });

    [Fact]
    public Task Escape_MeansLater() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);

        // wxWidgets turns Escape and the close box into a click on the button with the escape id.
        dialog.EscapeId.Should().Be(dialog.LaterButton.Id);
        dialog.FindWindow(dialog.LaterButton.Id).Should().BeSameAs(dialog.LaterButton);
        dialog.LaterButton.Id.Should().NotBe(dialog.InstallButton.Id);
    });

    [Fact]
    public Task Escape_ClosesTheDialog_WithLatersId_AndInstallsNothing() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);

        // Escape, once the dialog's own loop runs, to the field that has the focus, as the user presses it.
        Application.Post(async () => {
            await Gui.WaitUntil(() => dialog.IsModal);
            WindowMessages.PostKeyDown(Window.FindFocus()?.NativeHandle ?? dialog.NativeHandle, WindowMessages.Escape);
        });
        Gui.EndModalLater(dialog, StandardId.Close);
        var closedWith = dialog.ShowModal();
        await Task.Yield();

        closedWith.Should().Be(dialog.LaterButton.Id);
        dialog.InstallerStarted.Should().BeFalse();
        _updates.Installs.Should().BeEmpty();
    });

    [Fact]
    public Task TheGauge_IsHidden_UntilTheDownloadStarts_AndIsNamedByItsLabel() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);
        dialog.ProgressGauge.IsShown.Should().BeFalse();
        dialog.ProgressLabel.IsShown.Should().BeFalse();

        dialog.ShowDownloading();

        dialog.ProgressGauge.IsShown.Should().BeTrue();
        dialog.ProgressLabel.IsShown.Should().BeTrue();
        dialog.InstallButton.IsEnabled.Should().BeFalse("the download is already under way");
        var children = dialog.Children.ToList();
        children[children.IndexOf(dialog.ProgressGauge) - 1].Should().BeSameAs(dialog.ProgressLabel);
        dialog.ProgressLabel.Label.Should().Be("Download progress:");
        AccessibilityInfo.Of(dialog.ProgressGauge).Name.Should().Be("Download progress:");
    });

    [Fact]
    public Task TheProgress_IsAnnouncedEvery25Percent() => Gui.WithFrame(frame => {
        using var dialog = Create(frame);
        dialog.ShowDownloading();
        List<string?> said = [];

        foreach (var fraction in Fractions) {
            var before = dialog.Announcer.LastMessage;
            dialog.ShowProgress(fraction);
            if (dialog.Announcer.LastMessage != before) {
                said.Add(dialog.Announcer.LastMessage);
            }
        }

        said.Should().Equal("25% downloaded", "75% downloaded", "100% downloaded");
        dialog.ProgressGauge.Value.Should().Be(100);
    });

    [Theory]
    [InlineData(0, 0.0, null)]
    [InlineData(0, 0.24, null)]
    [InlineData(0, 0.25, 25)]
    [InlineData(0, 0.8, 75)]
    [InlineData(25, 0.49, null)]
    [InlineData(25, 0.5, 50)]
    [InlineData(75, 1.0, 100)]
    [InlineData(100, 1.0, null)]
    [InlineData(0, 2.0, 100)]
    [InlineData(0, Double.NaN, null)]
    public void NextAnnouncement_IsTheStepReached(int announced, double fraction, int? expected) {
        UpdateDialog.NextAnnouncement(announced, fraction).Should().Be(expected);
    }

    [Fact]
    public Task InstallNow_DownloadsWithProgress_ThenClosesWithTheInstallerStarted() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        var downloading = new TaskCompletionSource<bool>();
        _updates.Install = async (_, progress, _) => {
            downloading.SetResult(dialog.IsDownloading && dialog.ProgressGauge.IsShown);
            progress.Report(0.5);
            await Task.Delay(100, TestContext.Current.CancellationToken);
            return true;
        };

        await dialog.InstallAsync();

        (await downloading.Task).Should().BeTrue("the gauge shows while the installer downloads");
        _updates.Installs.Should().Equal(FakeUpdateService.Sample);
        dialog.InstallerStarted.Should().BeTrue();
        dialog.IsDownloading.Should().BeFalse();
    });

    [Fact]
    public Task AFailedInstall_ShowsAnError_AndOffersInstallNowAgain() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        _updates.Install = static (_, _, _) => Task.FromResult(false);
        List<ShownMessage> shown = [];
        dialog.ShowModalDialog = box => {
            var message = box.Should().BeOfType<MessageDialog>().Subject;
            shown.Add(new ShownMessage(message.Message, message.MessageDialogStyle));
            return StandardId.Ok;
        };

        await dialog.InstallAsync();

        shown.Should().ContainSingle().Which.Message.Should().Be(
            "The update couldn't be downloaded or wasn't signed by Oire, so nothing was installed. Try again later.");
        shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
        dialog.InstallerStarted.Should().BeFalse();
        dialog.InstallButton.IsEnabled.Should().BeTrue();
        dialog.ProgressGauge.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task AnInstallThatThrows_IsAFailureToo() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        _updates.Install = static (_, _, _) => throw new IOException("Disk full");
        var errors = 0;
        dialog.ShowModalDialog = _ => {
            errors++;
            return StandardId.Ok;
        };

        await dialog.InstallAsync();

        errors.Should().Be(1);
        dialog.InstallerStarted.Should().BeFalse();
    });

    [Fact]
    public Task Later_DuringTheDownload_CancelsIt() => Gui.WithFrame(async frame => {
        using var dialog = Create(frame);
        var canceled = new TaskCompletionSource();
        _updates.Install = async (_, _, token) => {
            await Task.Delay(System.Threading.Timeout.Infinite, token).ContinueWith(
                _ => canceled.SetResult(), TaskScheduler.Default);
            token.ThrowIfCancellationRequested();
            return true;
        };
        var errors = 0;
        dialog.ShowModalDialog = _ => {
            errors++;
            return StandardId.Ok;
        };

        var install = dialog.InstallAsync();
        WindowMessages.ClickButton(dialog.NativeHandle, dialog.LaterButton.Id, dialog.LaterButton.NativeHandle);
        await canceled.Task.WaitAsync(Gui.Timeout);
        await install;

        dialog.InstallerStarted.Should().BeFalse();
        errors.Should().Be(0, "canceling isn't an error");
    });
}
