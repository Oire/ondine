using AwesomeAssertions;
using Oire.Ondine.Services;
using Oire.Ondine.Tests.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="NotifyIconService"/>: what it asks of the shell, and what it makes of the messages the shell sends its
/// window, sent here as real messages to that window. Only <see cref="ARealIcon_IsAddedAndTakenOutAgain"/> puts an
/// icon in the real system tray, and it takes it out.
/// </summary>
public sealed class NotifyIconServiceTests {
    private static readonly nint Picture = 42;

    private const uint WmMouseMove = 0x0200;
    private const uint WmRButtonUp = 0x0205;

    /// <summary>What the shell sends under version 4: the event and the icon's id in lParam, a point in wParam.</summary>
    private static void Notify(NotifyIconService service, uint notification, int x = 0, int y = 0) =>
        WindowMessages.Send(service.WindowHandle, NotifyIconService.CallbackMessage,
            (nint)(((y & 0xFFFF) << 16) | (x & 0xFFFF)),
            (nint)((NotifyIconService.IconId << 16) | notification));

    [Fact]
    public Task Show_AddsTheIcon_ThenAsksForVersion4_ThenOnlyChangesIt() => Gui.Run(() => {
        var shell = new FakeTrayShell();
        using var service = new NotifyIconService(shell);

        service.Show(Picture, "Ondine: 2 downloading").Should().BeTrue();
        service.Show(Picture, "Ondine: 1 downloading").Should().BeTrue();

        shell.Calls.Should().Equal("add Ondine: 2 downloading", "version 4", "modify Ondine: 1 downloading");
        shell.LastAdd.Should().Be((service.WindowHandle, NotifyIconService.IconId, NotifyIconService.CallbackMessage,
            Picture));
        service.IsShown.Should().BeTrue();
    });

    [Fact]
    public Task AnIconTheShellLost_IsAddedAgain_WithVersion4() => Gui.Run(() => {
        var shell = new FakeTrayShell();
        using var service = new NotifyIconService(shell);
        service.Show(Picture, "a");
        shell.AcceptsModify = false;

        service.Show(Picture, "b").Should().BeTrue();

        shell.Calls.Should().Equal("add a", "version 4", "modify b", "add b", "version 4");
    });

    [Fact]
    public Task AnIconTheShellRefuses_IsNotShown_AndIsTriedAgainOnTheNextShow() => Gui.Run(() => {
        var shell = new FakeTrayShell { AcceptsAdd = false };
        using var service = new NotifyIconService(shell);

        service.Show(Picture, "a").Should().BeFalse();
        service.IsShown.Should().BeFalse();

        shell.AcceptsAdd = true;
        service.Show(Picture, "a").Should().BeTrue();

        shell.Calls.Should().Equal("add a", "add a", "version 4");
    });

    [Theory]
    [InlineData(NotifyIconService.NinKeySelect)]
    [InlineData(NotifyIconService.NinSelect)]
    [InlineData(NotifyIconService.WmLButtonDblClk)]
    public Task EnterSpaceAClickOrADoubleClick_RaiseSelected(uint notification) => Gui.Run(() => {
        using var service = new NotifyIconService(new FakeTrayShell());
        service.Show(Picture, "a");
        var selected = 0;
        var menus = 0;
        service.Selected += (_, _) => selected++;
        service.MenuRequested += (_, _) => menus++;

        Notify(service, notification);

        selected.Should().Be(1);
        menus.Should().Be(0);
    });

    [Theory]
    [InlineData(1830, 1050)]
    [InlineData(-1200, 700)]
    public Task TheMenuKey_RaisesMenuRequested_OnceAtThePointTheShellGives(int x, int y) => Gui.Run(() => {
        using var service = new NotifyIconService(new FakeTrayShell());
        service.Show(Picture, "a");
        List<Point> requested = [];
        var selected = 0;
        service.MenuRequested += (_, at) => requested.Add(at);
        service.Selected += (_, _) => selected++;

        // A right-click: the button's own messages, then WM_CONTEXTMENU, which is the only one that opens the menu.
        Notify(service, WmRButtonUp, x, y);
        Notify(service, WmMouseMove, x, y);
        Notify(service, NotifyIconService.WmContextMenu, x, y);

        requested.Should().Equal(new Point(x, y));
        selected.Should().Be(0);
    });

    [Fact]
    public Task AHandlerThatThrows_DoesNotEscapeIntoWindows() => Gui.Run(() => {
        using var service = new NotifyIconService(new FakeTrayShell());
        var calls = 0;
        service.Selected += (_, _) => {
            calls++;
            throw new InvalidOperationException("Broken");
        };

        // The process would end, rather than the test fail, if it escaped into Windows' call.
        Notify(service, NotifyIconService.NinKeySelect);
        Notify(service, NotifyIconService.NinKeySelect);

        calls.Should().Be(2, "the message reached the handler, and the icon goes on answering after it threw");
        Gui.TakeUnhandled().Should().BeEmpty();
    });

    [Fact]
    public Task AShellThatRefusesVersion4_StillShowsTheIcon() => Gui.Run(() => {
        var shell = new FakeTrayShell { AcceptsVersion = false };
        using var service = new NotifyIconService(shell);

        service.Show(Picture, "a").Should().BeTrue();

        shell.Calls.Should().StartWith(["add a", "version 4"]);
        service.IsShown.Should().BeTrue("it answers the mouse, if not the keyboard");
    });

    [Fact]
    public Task WhenTheSystemTrayStartsAgain_TheIconIsAddedBack_WithVersion4() => Gui.Run(() => {
        var shell = new FakeTrayShell();
        using var service = new NotifyIconService(shell);
        service.Show(Picture, "a");

        WindowMessages.Send(service.WindowHandle, service.TaskbarCreatedMessage, 0, 0);

        service.TaskbarCreatedMessage.Should().NotBe(0u);
        shell.Calls.Should().Equal("add a", "version 4", "add a", "version 4");
        service.IsShown.Should().BeTrue();
    });

    [Fact]
    public Task WhenTheSystemTrayStartsAgain_ARemovedIconStaysOut() => Gui.Run(() => {
        var shell = new FakeTrayShell();
        using var service = new NotifyIconService(shell);
        service.Show(Picture, "a");
        service.Remove();

        WindowMessages.Send(service.WindowHandle, service.TaskbarCreatedMessage, 0, 0);

        shell.Calls.Should().Equal("add a", "version 4", "delete");
        service.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task ShowMenu_HandsTheItemsAndThePointToTheShell() => Gui.Run(() => {
        var shell = new FakeTrayShell { Choose = static items => items.Count - 1 };
        using var service = new NotifyIconService(shell);

        var chosen = service.ShowMenu(["&Show Ondine", null, "E&xit"], new Point(10, 20), rightToLeft: true);

        chosen.Should().Be(2);
        shell.Menus.Should().ContainSingle();
        shell.Menus[0].Items.Should().Equal("&Show Ondine", null, "E&xit");
        (shell.Menus[0].X, shell.Menus[0].Y, shell.Menus[0].RightToLeft).Should().Be((10, 20, true));
    });

    [Fact]
    public Task Dispose_TakesTheIconOut_AndDestroysTheWindow_Once() => Gui.Run(() => {
        var shell = new FakeTrayShell();
        var service = new NotifyIconService(shell);
        service.Show(Picture, "a");
        var window = service.WindowHandle;

        service.Dispose();
        service.Dispose();

        shell.Calls.Should().Equal("add a", "version 4", "delete");
        WindowMessages.Exists(window).Should().BeFalse();
        var showing = () => service.Show(Picture, "a");
        showing.Should().Throw<ObjectDisposedException>();
    });

    [Fact]
    public Task Dispose_WithNoIconShown_AsksTheShellNothing() => Gui.Run(() => {
        var shell = new FakeTrayShell();
        var service = new NotifyIconService(shell);

        service.Dispose();

        shell.Calls.Should().BeEmpty();
    });

    [Fact]
    public async Task RemoveAll_TakesEveryIconOut_FromAnyThread() {
        var shell = new FakeTrayShell();
        var service = await Gui.Run(() => {
            var made = new NotifyIconService(shell);
            made.Show(Picture, "a");
            return made;
        });

        try {
            await Task.Run(NotifyIconService.RemoveAll, TestContext.Current.CancellationToken);

            shell.Calls.Should().Equal("add a", "version 4", "delete");
            service.IsShown.Should().BeFalse();
        } finally {
            await Gui.Run(service.Dispose);
        }

        shell.Calls.Should().HaveCount(3, "an icon already taken out isn't taken out again");
    }

    [Fact]
    public async Task TheService_CannotBeMadeOffTheGuiThread() {
        var making = () => new NotifyIconService(new FakeTrayShell());

        await Task.Run(() => making.Should().Throw<InvalidOperationException>());
    }

    [Fact]
    public Task ARealIcon_IsAddedAndTakenOutAgain() => Gui.Run(() => {
        var shell = new WindowsTrayShell();
        var service = new NotifyIconService(shell);
        nint window;
        try {
            window = service.WindowHandle;
            service.Show(TestIcon, "Ondine test icon").Should().BeTrue("the test runs with a system tray");
            shell.Modify(window, NotifyIconService.IconId, TestIcon, "Ondine test icon, changed")
                .Should().BeTrue("the icon is in the system tray");
            shell.SetVersion(window, NotifyIconService.IconId).Should().BeTrue("the shell takes version 4");
        } finally {
            service.Dispose();
        }

        // The shell no longer knows an icon with that window and id.
        new WindowsTrayShell().Modify(window, NotifyIconService.IconId, TestIcon, "gone").Should().BeFalse();
        new WindowsTrayShell().Delete(window, NotifyIconService.IconId).Should().BeFalse();
    });

    /// <summary>Windows' standard application icon, which nobody frees.</summary>
    private static nint TestIcon => LoadIcon(0, 32512);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "LoadIconW", ExactSpelling = true)]
    [System.Runtime.InteropServices.DefaultDllImportSearchPaths(
        System.Runtime.InteropServices.DllImportSearchPath.System32)]
    private static extern nint LoadIcon(nint instance, nint name);
}
