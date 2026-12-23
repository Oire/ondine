using AwesomeAssertions;
using Oire.Ondine.Ui;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="ToastPresenter.UseToasts"/>, with shortcuts in a temporary folder. No notification is shown: Windows is
/// only asked whether it could.
/// </summary>
public sealed class ToastPresenterTests: IDisposable {
    private readonly string _root = Path.Combine(Path.GetTempPath(), "OndineTests", Guid.NewGuid().ToString("N"));
    private readonly string _dataFolder;
    private readonly string _shortcut;
    private readonly string _ownShortcut;

    public ToastPresenterTests() {
        _dataFolder = Path.Combine(_root, "Data");
        _shortcut = Path.Combine(_root, "Programs", App.ToastShortcutPath);
        _ownShortcut = Path.Combine(_dataFolder, ToastPresenter.OwnShortcutName);
        Directory.CreateDirectory(_dataFolder);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public Task TheInstallersShortcut_GivesToasts() => Gui.Run(() => {
        var before = InstallShortcut();

        ToastPresenter.UseToasts(_shortcut, _dataFolder).Should().BeTrue();

        File.ReadAllBytes(_shortcut).Should().Equal(before, "the installer's shortcut isn't touched");
        Directory.EnumerateFileSystemEntries(_dataFolder).Should().BeEmpty("the shortcut made for wxWidgets goes at once");
    });

    [Fact]
    public Task AShortcutLeftFromAnEarlierStart_IsReplacedAndDeleted() => Gui.Run(() => {
        InstallShortcut();
        File.WriteAllText(_ownShortcut, "half written");

        ToastPresenter.UseToasts(_shortcut, _dataFolder).Should().BeTrue();

        Directory.EnumerateFileSystemEntries(_dataFolder).Should().BeEmpty();
    });

    [Fact]
    public Task AFileThatCantBeDeleted_GivesBalloonsAndDoesntThrow() => Gui.Run(() => {
        InstallShortcut();
        using var held = new FileStream(_ownShortcut, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

        ToastPresenter.UseToasts(_shortcut, _dataFolder).Should().BeFalse();
    });

    [Fact]
    public Task NoShortcutAndNoFolderForIt_GivesBalloons() => Gui.Run(() => {
        ToastPresenter.UseToasts(_shortcut, _dataFolder).Should().BeFalse(
            "Windows doesn't know Ondine's ID, so a toast might not show at all");

        File.Exists(_shortcut).Should().BeFalse();
        Directory.EnumerateFileSystemEntries(_dataFolder).Should().BeEmpty();
    });

    [Fact]
    public Task NoShortcutButItsFolder_HasWxWidgetsMakeIt() => Gui.Run(() => {
        Directory.CreateDirectory(Path.GetDirectoryName(_shortcut)!);

        ToastPresenter.UseToasts(_shortcut, _dataFolder).Should().BeTrue();

        File.Exists(_shortcut).Should().BeTrue();
        Directory.EnumerateFileSystemEntries(_dataFolder).Should().BeEmpty();
    });

    /// <summary>The reason for the workaround; a wxWidgets that reads the shortcut makes it unnecessary.</summary>
    [Fact]
    public Task WxWidgetsItself_RefusesTheInstallersShortcut() => Gui.Run(() => {
        InstallShortcut();

        NotificationMessage.MswUseToasts(_shortcut, App.AppUserModelId).Should().BeFalse(
            "once wxWidgets reads what Inno Setup writes, ToastPresenter.UseToasts can give it this shortcut itself");
    });

    /// <summary>Makes the Start menu shortcut as Setup does, and returns its bytes.</summary>
    private byte[] InstallShortcut() {
        Directory.CreateDirectory(Path.GetDirectoryName(_shortcut)!);
        InnoShortcut.Write(_shortcut, App.AppUserModelId);
        return File.ReadAllBytes(_shortcut);
    }
}
