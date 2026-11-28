using AwesomeAssertions;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// The main window telling the user that the torrent list couldn't be read at startup: in an error box, at once when
/// the window is shown and free, else once it is.
/// </summary>
public sealed class MainWindowUnreadableListTests: IDisposable {
    private const string Message =
        "Ondine couldn't read its torrent list. Torrents you add now won't be kept. Restart Ondine to try again.";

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

    /// <summary>The message boxes shown, each closed with OK; any other dialog is closed with Cancel.</summary>
    private static List<ShownMessage> CaptureBoxes(MainWindow window) {
        List<ShownMessage> shown = [];
        window.ShowModalDialog = dialog => {
            if (dialog is MessageDialog box) {
                shown.Add(new ShownMessage(box.Message, box.MessageDialogStyle));
                return StandardId.Ok;
            }

            return StandardId.Cancel;
        };
        return shown;
    }

    [Fact]
    public Task TheMessage_IsPlain() => Gui.Run(() => {
        MainWindow.UnreadableListMessage.Should().Be(Message);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AShownWindow_SaysSoInAnErrorBox() => WithWindow(async window => {
        var shown = CaptureBoxes(window);

        window.ReportUnreadableList();
        await Gui.WaitUntil(() => shown.Count > 0);

        shown.Should().ContainSingle().Which.Message.Should().Be(Message);
        shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
        window.UnreadableListPending.Should().BeFalse();
    });

    [Fact]
    public Task AHiddenWindow_KeepsItForLater() => WithWindow(async window => {
        var shown = CaptureBoxes(window);

        window.ReportUnreadableList();
        await Task.Delay(200);

        shown.Should().BeEmpty("a hidden window opens no box");
        window.UnreadableListPending.Should().BeTrue();
    }, show: false);

    [Fact]
    public Task WhileADialogIsOpen_ItWaitsUntilTheDialogCloses() => WithWindow(async window => {
        List<string> shown = [];
        window.ShowModalDialog = dialog => {
            if (dialog is MessageDialog box) {
                shown.Add(box.Message);
                return StandardId.Ok;
            }

            // The restore fails while the Columns dialog is open.
            window.ReportUnreadableList();
            shown.Add("columns");
            return StandardId.Cancel;
        };

        window.ChooseColumns();
        await Gui.WaitUntil(() => shown.Count > 1);

        shown.Should().Equal("columns", Message);
        window.UnreadableListPending.Should().BeFalse();
    });

    [Fact]
    public Task ItIsShownOnce() => WithWindow(async window => {
        var shown = CaptureBoxes(window);

        window.ReportUnreadableList();
        await Gui.WaitUntil(() => shown.Count > 0);
        window.ChooseColumns();
        await Task.Delay(200);

        shown.Should().ContainSingle();
    });
}
