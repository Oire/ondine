using AwesomeAssertions;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Ui;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

public sealed class MainWindowHostTests: IDisposable {
    private readonly MainWindowFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public Task Current_IsNull_BeforeTheWindowIsMade_AndOnceItsGone() => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        host.Current.Should().BeNull();

        var window = host.Create();
        host.Current.Should().BeSameAs(window);

        window.Dispose();
        await Gui.WaitUntil(() => window.IsDestroyed);
        host.Current.Should().BeNull();
    });

    [Fact]
    public Task Create_Twice_IsRefused() => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var window = host.Create();
        try {
            host.Invoking(static h => h.Create()).Should().Throw<InvalidOperationException>();
        } finally {
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDestroyed);
    });

    [Fact]
    public Task Rebuild_ReplacesTheWindow_AndTheOldOnesHandlersGo() => Gui.Run(async () => {
        _fixture.Service.Snapshot = Torrents.Many("a", "b", "c");
        var host = _fixture.CreateHost();
        var old = host.Create();
        old.Show();
        old.TorrentList.FocusTorrent("b");
        var handlers = _fixture.HandlerCount;

        var rebuilt = host.Rebuild();
        try {
            await Gui.WaitUntil(() => old.IsDestroyed);

            host.Current.Should().BeSameAs(rebuilt);
            rebuilt.Should().NotBeSameAs(old);
            rebuilt.IsShown.Should().BeTrue("the old window was shown");
            _fixture.HandlerCount.Should().Be(handlers, "only the new window's handlers are left");
            rebuilt.TorrentList.FocusedTorrent!.Id.Should().Be("b", "the focus stays on the same torrent");

            // The old window's handlers really are gone: an event reaches the new one only, with no error.
            _fixture.KillSwitch.Change(KillSwitchState.Protected);
            await Gui.WaitUntil(() => rebuilt.StatusFields[2] == "Protected by the VPN");
        } finally {
            rebuilt.Dispose();
        }

        await Gui.WaitUntil(() => rebuilt.IsDestroyed);
        _fixture.HandlerCount.Should().Be(0);
    });

    [Fact]
    public Task Rebuild_KeepsAHiddenWindowHidden() => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var old = host.Create();

        var rebuilt = host.Rebuild();
        try {
            rebuilt.IsShown.Should().BeFalse();
        } finally {
            rebuilt.Dispose();
        }

        await Gui.WaitUntil(() => old.IsDestroyed && rebuilt.IsDestroyed);
    });

    [Fact]
    public Task ARebuiltWindow_TakesTheLayoutDirectionInForceWhenItsMade() => Gui.Run(async () => {
        var host = _fixture.CreateHost();
        var old = host.Create();
        var direction = Application.LayoutDirection;
        MainWindow? rebuilt = null;

        try {
            Application.LayoutDirection = LayoutDirection.RightToLeft;
            rebuilt = host.Rebuild();

            rebuilt.LayoutDirection.Should().Be(LayoutDirection.RightToLeft);
        } finally {
            Application.LayoutDirection = direction;
            rebuilt?.Dispose();
        }

        await Gui.WaitUntil(() => old.IsDestroyed && (rebuilt?.IsDestroyed ?? true));
    });
}
