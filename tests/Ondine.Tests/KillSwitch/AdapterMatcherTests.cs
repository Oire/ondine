using System.Net;
using System.Net.NetworkInformation;
using AwesomeAssertions;
using Oire.Ondine.KillSwitch;
using static Oire.Ondine.Tests.KillSwitch.FakeNetworkSource;

namespace Oire.Ondine.Tests.KillSwitch;

public sealed class AdapterMatcherTests {
    private static readonly AdapterInfo Ethernet =
        Adapter("Ethernet", "192.168.1.10", id: "{11111111-1111-1111-1111-111111111111}");

    private static readonly AdapterInfo WireGuard =
        Adapter("wg-home", "10.64.0.2", id: "{22222222-2222-2222-2222-222222222222}");

    [Fact]
    public void Find_TakesTheAdapterWithTheName() {
        AdapterMatcher.Find([Ethernet, WireGuard], "wg-home", null).Should().Be(WireGuard);
    }

    [Fact]
    public void Find_TheIdComesBeforeTheName() {
        AdapterMatcher.Find([Ethernet, WireGuard], "wg-home", Ethernet.Id).Should().Be(Ethernet);
    }

    [Fact]
    public void Find_AnotherAdapterThatTookTheNameUnderANewId_GivesNull() {
        // The VPN's adapter, "Ethernet 3", was uninstalled, and a USB network adapter got its name.
        var dongle = Adapter("Ethernet 3", "192.168.1.20", id: "{55555555-5555-5555-5555-555555555555}") with {
            Kind = NetworkInterfaceType.Ethernet,
        };

        AdapterMatcher.Find([Ethernet, dongle], "Ethernet 3", "{66666666-6666-6666-6666-666666666666}")
            .Should().BeNull("binding to it would send the torrents outside the VPN");
    }

    [Theory]
    [InlineData(NetworkInterfaceType.Unknown)]
    [InlineData(NetworkInterfaceType.Ethernet)]
    [InlineData(NetworkInterfaceType.Tunnel)]
    [InlineData(NetworkInterfaceType.Wireless80211)]
    public void Find_OnlyAPppAdapterIsFoundByNameUnderANewId(NetworkInterfaceType kind) {
        var renumbered = Adapter("Office VPN", "10.8.0.9", id: "{44444444-4444-4444-4444-444444444444}") with {
            Kind = kind,
        };

        AdapterMatcher.Find([Ethernet, renumbered], "Office VPN", "{33333333-3333-3333-3333-333333333333}")
            .Should().BeNull();
    }

    [Fact]
    public void Find_WithoutAnAdapterOfThatName_FallsBackToTheId() {
        AdapterMatcher.Find([Ethernet, WireGuard], "renamed tunnel", WireGuard.Id.ToUpperInvariant())
            .Should().Be(WireGuard);
    }

    [Fact]
    public void Find_ThePppAdapterOfTheWindowsVpn_IsFoundByNameWithANewId() {
        var yesterday = Adapter("Office VPN", "10.8.0.5", id: "{33333333-3333-3333-3333-333333333333}") with {
            Kind = NetworkInterfaceType.Ppp,
        };
        var today = yesterday with {
            Id = "{44444444-4444-4444-4444-444444444444}",
            IPv4 = IPAddress.Parse("10.8.0.9"),
        };

        AdapterMatcher.Find([Ethernet, today], "Office VPN", yesterday.Id).Should().Be(today);
    }

    [Fact]
    public void Find_TheNameMustMatchExactly() {
        AdapterMatcher.Find([Ethernet, WireGuard], "WG-HOME", null).Should().BeNull();
        AdapterMatcher.Find([Ethernet, WireGuard], "wg", null).Should().BeNull();
    }

    [Theory]
    [InlineData("Tailscale", "{99999999-9999-9999-9999-999999999999}")]
    [InlineData(null, null)]
    [InlineData("", "")]
    public void Find_NoMatch_GivesNull(string? name, string? id) {
        AdapterMatcher.Find([Ethernet, WireGuard], name, id).Should().BeNull();
    }
}
