using AwesomeAssertions;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Services;
using Oire.Ondine.Tests.Localization;
using Oire.Ondine.Tests.Services;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// <see cref="TrayIcon"/>, over a host of fake-backed windows and a fake shell: its menu, its tooltip, the keyboard
/// and the mouse on the icon, and close to tray. The shell's messages are sent to the icon's real window.
/// </summary>
public sealed class TrayIconTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();
    private readonly FakeTrayShell _shell = new();
    private readonly FakeNotificationSink _toasts = new();

    // What the settings say of close to tray, read each time the window closes.
    private bool _closeToTray;

    public void Dispose() => _fixture.Dispose();

    /// <summary>
    /// Runs <paramref name="body"/> with a host, its window (not shown) and a tray icon; afterwards the icon is
    /// disposed of and the window destroyed, whatever the body did.
    /// </summary>
    private Task WithTray(Func<MainWindowHost, MainWindow, TrayIcon, Task> body, bool closeToTray = false) =>
        Gui.Run(async () => {
            _closeToTray = closeToTray;
            var host = _fixture.CreateHost();
            var window = host.Create();
            window.TorrentList.StopUpdating();
            var tray = new TrayIcon(host, _fixture.Service, _fixture.KillSwitch, () => _closeToTray, _shell, _toasts);
            try {
                await body(host, window, tray);
            } finally {
                tray.Dispose();
                if (host.Current is { } current) {
                    current.Dispose();
                }

                if (!window.IsDisposed) {
                    window.Dispose();
                }
            }

            await Gui.WaitUntil(() => window.IsDisposed);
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

    /// <summary>What the shell sends the icon's window under version 4.</summary>
    private static void Notify(TrayIcon tray, uint notification, int x = 0, int y = 0) =>
        WindowMessages.Send(tray.Icon.WindowHandle, NotifyIconService.CallbackMessage,
            (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF)), (nint)((NotifyIconService.IconId << 16) | notification));

    /// <summary>The index of the menu item whose label starts with <paramref name="label"/>.</summary>
    private static Func<IReadOnlyList<string?>, int> Item(string label) =>
        items => items.ToList().FindIndex(item => item?.StartsWith(label, StringComparison.Ordinal) == true);

    [Fact]
    public Task TheIcon_IsInTheTray_WithTheTooltip_AndVersion4() => WithTray((_, _, tray) => {
        _shell.Calls.Should().StartWith(["add Ondine: 0 downloading", "version 4"]);
        tray.Icon.IsShown.Should().BeTrue();
    });

    [Fact]
    public Task TheIcon_IsOndinesOwn_AtTheSizeWindowsShowsSmallIconsAt() => WithTray((_, _, _) => {
        var icon = _shell.LastAdd!.Value.Icon;

        icon.Should().NotBe(NativeIcon.StandardIcon);
        NativeIconTests.SizeOf(icon).Should().Be((AppIcon.SmallIconSize, AppIcon.SmallIconSize));
    });

    [Theory]
    [InlineData(NotifyIconService.NinKeySelect)]
    [InlineData(NotifyIconService.NinSelect)]
    [InlineData(NotifyIconService.WmLButtonDblClk)]
    public Task EnterSpaceOrADoubleClickOnTheIcon_ShowTheWindowHiddenInTheTray(uint notification) =>
        WithTray(async (_, window, tray) => {
            window.Show();
            window.Close();
            window.IsShown.Should().BeFalse();

            Notify(tray, notification);
            await Gui.WaitUntil(() => window.IsShown);

            window.IsMinimized.Should().BeFalse();
            _shell.Menus.Should().BeEmpty();
        }, closeToTray: true);

    [Fact]
    public Task TheMenuKey_OpensTheMenuAtTheIcon_WithItsItemsAndTheSeparator() => WithTray((_, _, tray) => {
        Notify(tray, NotifyIconService.WmContextMenu, 1830, 1050);

        _shell.Menus.Should().ContainSingle();
        var (items, x, y, rightToLeft) = _shell.Menus[0];
        items.Should().Equal("&Show Ondine", "&Pause all", "&Resume all", null, "E&xit");
        (x, y).Should().Be((1830, 1050));
        rightToLeft.Should().BeFalse();
    });

    [Fact]
    public Task TheMenusExit_ChosenFromTheKeyboard_Exits() => WithTray(async (_, window, tray) => {
        window.Show();
        _shell.Choose = Item("E&xit");

        Notify(tray, NotifyIconService.WmContextMenu, 100, 100);
        await Gui.WaitUntil(() => window.IsDisposed);

        tray.IsDisposed.Should().BeTrue();
        _shell.Calls.Should().EndWith("delete");
    }, closeToTray: true);

    [Fact]
    public Task TheMenusShow_ChosenFromTheKeyboard_ShowsTheWindow() => WithTray(async (_, window, tray) => {
        _shell.Choose = Item("&Show");

        Notify(tray, NotifyIconService.WmContextMenu);
        await Gui.WaitUntil(() => window.IsShown);
    });

    [Fact]
    public Task TheMenusPauseAll_GoesThroughTheWindow() {
        _fixture.Service.Snapshot = [Torrents.Make("a", name: "Ubuntu")];

        return WithTray(async (_, window, tray) => {
            _shell.Choose = Item("&Pause");

            Notify(tray, NotifyIconService.WmContextMenu);
            await Gui.WaitUntil(() => window.Announcer.LastMessage == "Paused Ubuntu");

            _fixture.Service.Actions.Should().Equal("pause all");
        });
    }

    [Fact]
    public Task EscapeInTheMenu_DoesNothing() => WithTray(async (_, window, tray) => {
        Notify(tray, NotifyIconService.WmContextMenu);
        await Task.Delay(100);

        _shell.Menus.Should().ContainSingle("the menu was shown, and Escape closed it");
        window.IsShown.Should().BeFalse();
        tray.IsDisposed.Should().BeFalse();
        _fixture.Service.Actions.Should().BeEmpty();
    });

    [Fact]
    public Task InHebrew_TheMenuIsTranslatedAndRightToLeft() => Gui.Run(async () => {
        using var scope = new InterfaceLanguageScope();
        WindowCatalog.UseLanguage("he");
        var host = _fixture.CreateHost();
        var window = host.Create();
        window.TorrentList.StopUpdating();
        var tray = new TrayIcon(host, _fixture.Service, _fixture.KillSwitch, static () => false, _shell);
        try {
            Notify(tray, NotifyIconService.WmContextMenu);

            var (items, _, _, rightToLeft) = _shell.Menus.Should().ContainSingle().Subject;
            rightToLeft.Should().BeTrue();
            items.Should().HaveCount(5).And.NotContain("&Show Ondine");
            items.OfType<string>().Select(ColumnsDialogTests.Mnemonic)
                .Should().OnlyHaveUniqueItems().And.NotContainNulls();
        } finally {
            tray.Dispose();
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDisposed);
    });

    [Fact]
    public Task Dispose_TakesTheIconOutOfTheTray() => WithTray((_, _, tray) => {
        var window = tray.Icon.WindowHandle;

        tray.Dispose();

        _shell.Calls.Should().EndWith("delete");
        tray.Icon.IsShown.Should().BeFalse();
        WindowMessages.Exists(window).Should().BeFalse();
    });

    [Fact]
    public Task RebuildingTheMenu_KeepsItsItems() => WithTray((_, _, tray) => {
        tray.RebuildMenu();

        tray.MenuLevel.Labels.Should().HaveCount(4);
        tray.MenuLabels.Should().HaveCount(5, "with the separator before Exit");
    });

    [Fact]
    public Task WithCloseToTrayOn_ClosingTheWindowHidesIt() => WithTray((host, window, tray) => {
        window.Show();

        window.Close();

        window.IsDisposed.Should().BeFalse();
        window.IsBeingDeleted.Should().BeFalse();
        window.IsShown.Should().BeFalse();
        host.Current.Should().BeSameAs(window);
        tray.IsDisposed.Should().BeFalse("the icon keeps Ondine reachable");
    }, closeToTray: true);

    [Fact]
    public Task WithCloseToTrayOff_ClosingTheWindowExits_AndTheIconGoes() => WithTray(async (host, window, tray) => {
        window.Show();

        window.Close();
        await Gui.WaitUntil(() => window.IsDisposed);

        tray.IsDisposed.Should().BeTrue("no icon is left in the tray once Ondine ends");
        host.Current.Should().BeNull();
    });

    [Fact]
    public Task CloseToTray_IsReadFromTheSettingsEachTimeTheWindowCloses() => WithTray(async (_, window, tray) => {
        window.Show();
        _closeToTray = true;
        window.Close();
        window.IsShown.Should().BeFalse();
        window.IsDisposed.Should().BeFalse();

        _closeToTray = false;
        tray.CloseToTray.Should().BeFalse();
        window.Close();
        await Gui.WaitUntil(() => window.IsDisposed);
    });

    [Fact]
    public Task TheMenusExit_ExitsEvenWithCloseToTrayOn() => WithTray(async (_, window, tray) => {
        window.Show();

        tray.Exit();
        await Gui.WaitUntil(() => window.IsDisposed);

        tray.IsDisposed.Should().BeTrue();
    }, closeToTray: true);

    [Fact]
    public Task FileExit_ExitsEvenWithCloseToTrayOn() => WithTray(async (_, window, tray) => {
        window.Show();
        var exit = window.MenuItemsOf("File").Single(static item => item.Label.StartsWith("E&xit", StringComparison.Ordinal));

        WindowMessages.ChooseMenuItem(window.NativeHandle, exit.Id);
        await Gui.WaitUntil(() => window.IsDisposed);

        tray.IsDisposed.Should().BeTrue();
    }, closeToTray: true);

    [Fact]
    public Task Show_BringsBackAWindowHiddenInTheTray() => WithTray((_, window, tray) => {
        window.Show();
        window.Close();
        window.IsShown.Should().BeFalse();

        tray.ShowWindow();

        window.IsShown.Should().BeTrue();
        window.IsMinimized.Should().BeFalse();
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

        rebuilt.IsDisposed.Should().BeFalse();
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

            // The window is in the background, where screen readers don't hear it, so it's told as well.
            _toasts.Shown.Should().Equal(
                ("Ondine", "Paused Ubuntu", MessageIcon.Information),
                ("Ondine", "Resumed Ubuntu", MessageIcon.Information)
            );
        });
    }

    [Fact]
    public Task TheTooltip_SaysWhatOndineIsDoing_AndFollowsTheKillSwitch() {
        _fixture.Service.Snapshot = [Torrents.Make("a"), Torrents.Make("b")];

        return WithTray(async (_, _, tray) => {
            tray.Tooltip.Should().Be("Ondine: 2 downloading");

            await Task.Run(() => _fixture.KillSwitch.Change(KillSwitchState.Protected));
            await Gui.WaitUntil(() => tray.Tooltip == "Ondine: Protected by the VPN, 2 downloading");
            _shell.Calls[^1].Should().Be("modify Ondine: Protected by the VPN, 2 downloading", "the shell has it too");

            _fixture.Service.Snapshot = [Torrents.Make("a")];
            tray.UpdateTooltip();
            tray.Tooltip.Should().Be("Ondine: Protected by the VPN, 1 downloading");
            _shell.Calls[^1].Should().Be("modify Ondine: Protected by the VPN, 1 downloading");
        });
    }

    [Fact]
    public Task AnIconTheShellRefused_IsAddedOnTheNextUpdate() {
        _shell.AcceptsAdd = false;

        return WithTray((_, _, tray) => {
            tray.Icon.IsShown.Should().BeFalse("the shell isn't ready, as before Explorer has started");

            _shell.AcceptsAdd = true;
            tray.UpdateTooltip();

            _shell.Calls.Count(static call => call.StartsWith("add ", StringComparison.Ordinal)).Should().Be(2);
            tray.Icon.IsShown.Should().BeTrue();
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
