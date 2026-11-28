using AwesomeAssertions;
using Oire.Ondine.Services;
using Oire.Ondine.Tests.Localization;
using Oire.Ondine.Ui;
using Oire.Ondine.Utils;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Help, then User manual (F1): the manual in the interface language, else the English one, opened in the default
/// browser, and an error when it isn't there or Windows can't open it. Nothing here opens a real browser.
/// </summary>
public sealed class MainWindowManualTests: IDisposable {
    private readonly string _appFolder = Path.Combine(Path.GetTempPath(), "ondine-help-" + Guid.NewGuid().ToString("N"));
    private readonly MainWindowFixture _fixture = new();

    public void Dispose() {
        _fixture.Dispose();
        if (Directory.Exists(_appFolder)) {
            Directory.Delete(_appFolder, recursive: true);
        }
    }

    /// <summary>
    /// Builds and shows a window looking for the manual in a temporary folder, with the interface said to be in
    /// <paramref name="language"/>, runs <paramref name="body"/> with what the window opened, then destroys it.
    /// </summary>
    private Task WithWindow(string language, Func<MainWindow, List<string>, Task> body) => Gui.Run(async () => {
        using var scope = new InterfaceLanguageScope();
        InterfaceLanguage.Current = language;
        var window = _fixture.Create();
        List<string> opened = [];
        try {
            window.TorrentList.StopUpdating();
            window.AppFolder = _appFolder;
            window.OpenManual = path => {
                opened.Add(path);
                return true;
            };
            window.Show();
            await body(window, opened);
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    private Task WithWindow(string language, Action<MainWindow, List<string>> body) =>
        WithWindow(language, (window, opened) => {
            body(window, opened);
            return Task.CompletedTask;
        });

    /// <summary>Puts a manual for <paramref name="language"/> in the temporary folder and returns its path.</summary>
    private string AddManual(string language) {
        var path = Path.Combine(_appFolder, ManualLocator.HelpFolderName, language, ManualLocator.ManualFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "<!DOCTYPE html>");
        return path;
    }

    /// <summary>Answers every dialog with OK, keeping what each one said.</summary>
    private static List<ShownMessage> CaptureMessages(MainWindow window) {
        List<ShownMessage> shown = [];
        window.ShowModalDialog = dialog => {
            var box = dialog.Should().BeOfType<MessageDialog>().Subject;
            shown.Add(new ShownMessage(box.Message, box.MessageDialogStyle));
            return StandardId.Ok;
        };
        return shown;
    }

    private static MenuItem UserManualItem(MainWindow window) =>
        window.MenuItemsOf("Help").Single(static item => item.Label == "User &manual\tF1");

    [Fact]
    public Task UserManual_IsEnabled_AndOpensTheManualOfTheInterfaceLanguage() {
        AddManual("en");
        var french = AddManual("fr");

        return WithWindow("fr", (window, opened) => {
            var shown = CaptureMessages(window);
            var item = UserManualItem(window);
            item.Enabled.Should().BeTrue();

            // Through wxWidgets' own handling of the menu command.
            WindowMessages.ChooseMenuItem(window.NativeHandle, item.Id);

            opened.Should().Equal(french);
            shown.Should().BeEmpty();
        });
    }

    [Fact]
    public Task F1_OpensTheManual() {
        var english = AddManual("en");

        return WithWindow("en", async (window, opened) => {
            window.TorrentList.SetFocus();

            // Posted as a real key arrives, so the menu's accelerator table turns it into the menu command.
            WindowMessages.PostKeyDown(Window.FindFocus()?.NativeHandle ?? window.NativeHandle, WindowMessages.F1);
            await Gui.WaitUntil(() => opened.Count > 0);

            opened.Should().Equal(english);
        });
    }

    [Fact]
    public Task WithNoManualInTheInterfaceLanguage_TheEnglishOneOpens() {
        var english = AddManual("en");

        return WithWindow("he", (window, opened) => {
            window.ShowUserManual();

            opened.Should().Equal(english);
        });
    }

    [Fact]
    public Task AMissingManual_IsAnError_AndNothingOpens() => WithWindow("de", (window, opened) => {
        var shown = CaptureMessages(window);

        window.ShowUserManual();

        opened.Should().BeEmpty();
        shown.Should().ContainSingle().Which.Message.Should()
            .Be("Can't find the user manual. Reinstall Ondine to get it back.");
        shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
    });

    [Fact]
    public Task AManualWindowsCannotOpen_IsAnError() {
        AddManual("en");

        return WithWindow("en", (window, _) => {
            var shown = CaptureMessages(window);
            window.OpenManual = static _ => false;

            window.ShowUserManual();

            shown.Should().ContainSingle().Which.Message.Should().Be("Can't open the user manual.");
            shown[0].Style.Should().HaveFlag(MessageDialogStyle.IconError);
        });
    }

    [Fact]
    public Task ByDefault_TheManualIsLookedForNextToTheExe() => Gui.Run(async () => {
        var window = _fixture.Create();
        try {
            window.TorrentList.StopUpdating();
            window.AppFolder.Should().Be(AppContext.BaseDirectory);
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });
}
