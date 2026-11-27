using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.KillSwitch;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

public class StatusBarTextTests {
    [Fact]
    public void Counts_SayHowManyTorrentsThereAre_WithoutAFilter() {
        StatusBarText.Counts(12, 12, ListFilter.All).Should().Be("12 torrents");
        StatusBarText.Counts(1, 1, ListFilter.All).Should().Be("1 torrent");
        StatusBarText.Counts(0, 0, ListFilter.All).Should().Be("0 torrents");
    }

    [Fact]
    public void Counts_SayHowManyAreShown_WithAFilter() {
        StatusBarText.Counts(3, 12, ListFilter.Seeding).Should().Be("Showing 3 of 12");
    }

    [Fact]
    public void Speeds_AreTheTotals() {
        using var culture = new CultureScope("en-US");
        IReadOnlyList<TorrentInfo> torrents = [
            Torrents.Make("a", downloadRate: 1024 * 1024, uploadRate: 100 * 1024),
            Torrents.Make("b", downloadRate: 512 * 1024, uploadRate: 200 * 1024),
        ];

        StatusBarText.Speeds(torrents).Should().Be("Down 1.5 MB/s, up 300 KB/s");
        StatusBarText.Speeds([]).Should().Be("Down 0 KB/s, up 0 KB/s");
    }

    [Fact]
    public void WithTheKillSwitchOff_NothingIsSaidAboutAVpn() {
        var network = StatusBarText.Network(KillSwitchState.Off, blockReason: null, isMetered: false, []);

        network.Should().BeEmpty();
    }

    [Fact]
    public void WithTheKillSwitchOn_TheStateIsShown() {
        StatusBarText.Network(KillSwitchState.Protected, null, false, []).Should().Be("Protected by the VPN");
        StatusBarText.Network(KillSwitchState.Blocked, "WireGuard is not connected", false, [])
            .Should().Be("Blocked: WireGuard is not connected");
        StatusBarText.Network(KillSwitchState.Blocked, null, false, []).Should().Be("Blocked, the VPN is off");
    }

    [Fact]
    public void AMeteredNetwork_IsMentioned_OnlyWhileTorrentsArePausedForIt() {
        IReadOnlyList<TorrentInfo> paused = [Torrents.Make("a", TorrentStatus.PausedMetered)];
        IReadOnlyList<TorrentInfo> running = [Torrents.Make("a")];

        StatusBarText.Network(KillSwitchState.Off, null, isMetered: true, paused)
            .Should().Be("Paused on a metered network");
        StatusBarText.Network(KillSwitchState.Off, null, isMetered: true, running).Should().BeEmpty();
        StatusBarText.Network(KillSwitchState.Off, null, isMetered: false, paused).Should().BeEmpty();
        StatusBarText.Network(KillSwitchState.Protected, null, isMetered: true, paused)
            .Should().Be("Protected by the VPN, Paused on a metered network");
    }

    [Fact]
    public void Fields_AreTheCountsTheSpeedsAndTheNetwork() {
        using var culture = new CultureScope("en-US");
        IReadOnlyList<TorrentInfo> torrents = [Torrents.Make("a"), Torrents.Make("b", TorrentStatus.Seeding)];

        var fields = StatusBarText.Fields(torrents, 1, ListFilter.Seeding, KillSwitchState.Off, null, false);

        fields.Should().Equal("Showing 1 of 2", "Down 0 KB/s, up 0 KB/s", "");
        fields.Should().HaveCount(StatusBarText.FieldCount);
    }
}
