using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

/// <summary><see cref="TrayTooltip"/>: what the tray icon's tooltip says.</summary>
public sealed class TrayTooltipTests {
    private static readonly IReadOnlyList<TorrentInfo> TwoDownloading = [
        Torrents.Make("a"),
        Torrents.Make("b"),
        Torrents.Make("c", TorrentStatus.Seeding, isComplete: true, progress: 1),
        Torrents.Make("d", TorrentStatus.Paused),
    ];

    [Fact]
    public void WithTheKillSwitchOff_ItSaysNothingAboutAVpn() {
        TrayTooltip.Text(KillSwitchState.Off, TwoDownloading).Should().Be("Ondine: 2 downloading");
    }

    [Fact]
    public void WhileProtected_ItSaysSo() {
        TrayTooltip.Text(KillSwitchState.Protected, TwoDownloading)
            .Should().Be("Ondine: Protected by the VPN, 2 downloading");
    }

    [Fact]
    public void WhileBlocked_ItSaysSo() {
        TrayTooltip.Text(KillSwitchState.Blocked, [Torrents.Make("a", TorrentStatus.BlockedByVpn)])
            .Should().Be("Ondine: Blocked, the VPN is off, 0 downloading");
    }

    [Fact]
    public void WithOneOrNone() {
        TrayTooltip.Text(KillSwitchState.Off, [Torrents.Make("a")]).Should().Be("Ondine: 1 downloading");
        TrayTooltip.Text(KillSwitchState.Off, []).Should().Be("Ondine: 0 downloading");
    }
}
