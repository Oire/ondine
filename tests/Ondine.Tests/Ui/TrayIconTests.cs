using AwesomeAssertions;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="TrayIcon"/>, over a host of fake-backed windows: its menu, its tooltip, and close to tray. Each test
/// takes its icon out of the tray before it ends.
/// </summary>
public sealed class TrayIconTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    /// <summary>
    /// Runs <paramref name="body"/> with a host, its window (not shown) and a tray icon; afterwards the icon is
    /// disposed of and the window destroyed, whatever the body did.
    /// </summary>
    private Task WithTray(Func<MainWindowHost, MainWindow, TrayIcon, Task> body, bool closeToTray = false) =>
        Gui.Run(async () => {
            var host = _fixture.CreateHost();
            var window = host.Create();
            window.TorrentList.StopUpdating();
            var tray = new TrayIcon(host, _fixture.Service, _fixture.KillSwitch, closeToTray);
            try {
                await body(host, window, tray);
            } finally {
                tray.Dispose();
                if (host.Current is { } current) {
                    current.Dispose();
                }

                if (!window.IsDestroyed) {
                    window.Dispose();
                }
            }

            await Gui.WaitUntil(() => window.IsDestroyed);
        });

    private Task WithTray(Action<MainWindowHost, MainWindow, TrayIcon> body, bool closeToTray = false) =>
        WithTray((host, window, tray) => {
            body(host, window, tray);
            return Task.CompletedTask;
        }, closeToTray);

    [Fact]
    public Task TheMenu_HasShowPauseAllResumeAllAndExit_WithTheirOwnMnemonics() => WithTray((_, _, tray) => {
        var labels = tray.MenuLevel.Labels;

        labels.Should().Equal("&Show Ondine", "&Pause all", "&Resume all", "E&xit");
        labels.Select(ColumnsDialogTests.Mnemonic).Should().OnlyHaveUniqueItems().And.NotContainNulls();
    });

    [Fact]
    public Task RebuildingTheMenu_KeepsItsItems() => WithTray((_, _, tray) => {
        tray.RebuildMenu();

        tray.MenuLevel.Labels.Should().HaveCount(4);
    });

    [Fact]
    public Task WithCloseToTrayOn_ClosingTheWindowHidesIt() => WithTray((host, window, tray) => {
        window.Show();

        window.Close();

        window.IsDestroyed.Should().BeFalse();
        window.IsBeingDeleted.Should().BeFalse();
        window.IsShown.Should().BeFalse();
        host.Current.Should().BeSameAs(window);
        tray.IsDisposed.Should().BeFalse("the icon keeps Ondine reachable");
    }, closeToTray: true);

    [Fact]
    public Task WithCloseToTrayOff_ClosingTheWindowExits_AndTheIconGoes() => WithTray(async (host, window, tray) => {
        window.Show();

        window.Close();
        await Gui.WaitUntil(() => window.IsDestroyed);

        tray.IsDisposed.Should().BeTrue("the application can only end once the icon is gone");
        host.Current.Should().BeNull();
    });

    [Fact]
    public Task SetCloseToTray_ChangesWhatClosingDoes() => WithTray(async (_, window, tray) => {
        window.Show();
        tray.SetCloseToTray(true);
        window.Close();
        window.IsShown.Should().BeFalse();
        window.IsDestroyed.Should().BeFalse();

        tray.SetCloseToTray(false);
        tray.CloseToTray.Should().BeFalse();
        window.Close();
        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public Task TheMenusExit_ExitsEvenWithCloseToTrayOn() => WithTray(async (_, window, tray) => {
        window.Show();

        tray.Exit();
        await Gui.WaitUntil(() => window.IsDestroyed);

        tray.IsDisposed.Should().BeTrue();
    }, closeToTray: true);

    [Fact]
    public Task FileExit_ExitsEvenWithCloseToTrayOn() => WithTray(async (_, window, tray) => {
        window.Show();
        var exit = window.MenuItemsOf("File").Single(static item => item.Label.StartsWith("E&xit", StringComparison.Ordinal));

        WindowMessages.ChooseMenuItem(window.NativeHandle, exit.Id);
        await Gui.WaitUntil(() => window.IsDestroyed);

        tray.IsDisposed.Should().BeTrue();
    }, closeToTray: true);

    [Fact]
    public Task Show_BringsBackAWindowHiddenInTheTray() => WithTray((_, window, tray) => {
        window.Show();
        window.Close();
        window.IsShown.Should().BeFalse();

        tray.ShowWindow();

        window.IsShown.Should().BeTrue();
        window.IsIconized.Should().BeFalse();
    }, closeToTray: true);

    [Fact]
    public Task Show_GoesToTheRebuiltWindow() => WithTray((host, window, tray) => {
        var rebuilt = host.Rebuild();

        tray.ShowWindow();

        rebuilt.IsShown.Should().BeTrue();
        window.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task ARebuiltWindow_StillHidesInTheTray() => WithTray((host, _, tray) => {
        var rebuilt = host.Rebuild();
        rebuilt.Show();

        rebuilt.Close();

        rebuilt.IsDestroyed.Should().BeFalse();
        rebuilt.IsShown.Should().BeFalse();
        tray.IsDisposed.Should().BeFalse();
    }, closeToTray: true);

    [Fact]
    public Task PauseAllAndResumeAll_GoThroughTheWindow() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu")];

        return WithTray(async (_, window, tray) => {
            await tray.PauseAllAsync();
            window.Announcer.LastMessage.Should().Be("Paused Ubuntu");
            await tray.ResumeAllAsync();

            _fixture.Service.Actions.Should().Equal("pause all", "resume all");
        });
    }

    [Fact]
    public Task TheTooltip_SaysWhatOndineIsDoing_AndFollowsTheKillSwitch() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b")];

        return WithTray(async (_, _, tray) => {
            tray.Tooltip.Should().Be("Ondine: 2 downloading");

            await Task.Run(() => _fixture.KillSwitch.Change(KillSwitchState.Protected));
            await Gui.WaitUntil(() => tray.Tooltip == "Ondine: Protected by the VPN, 2 downloading");

            _fixture.Service.Snapshot = [Torrents.Make("a")];
            tray.UpdateTooltip();
            tray.Tooltip.Should().Be("Ondine: Protected by the VPN, 1 downloading");
        });
    }

    [Fact]
    public Task OnceDisposed_ItLeavesTheKillSwitchAndTheWindowAlone() => WithTray((host, window, tray) => {
        _fixture.KillSwitch.HandlerCount.Should().Be(2, "the window's and the icon's");

        tray.Dispose();
        tray.Dispose();

        _fixture.KillSwitch.HandlerCount.Should().Be(1);
        host.HideOnClose().Should().BeFalse("closing exits once the icon is gone");
        var rebuilding = () => tray.RebuildMenu();
        rebuilding.Should().Throw<ObjectDisposedException>();
    }, closeToTray: true);
}
