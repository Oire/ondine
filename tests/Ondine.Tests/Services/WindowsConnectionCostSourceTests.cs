using System.Net.NetworkInformation;
using AwesomeAssertions;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="WindowsConnectionCostSource"/>: telling a VPN's adapter apart, and reading this machine's networks.
/// </summary>
public sealed class WindowsConnectionCostSourceTests {
    [Theory]
    [InlineData(WindowsConnectionCostSource.PppInterfaceType, "WAN Miniport (IKEv2)")]
    [InlineData(WindowsConnectionCostSource.VirtualInterfaceType, "WireGuard Tunnel")]
    [InlineData(WindowsConnectionCostSource.TunnelInterfaceType, null)]
    [InlineData(6u, "TAP-Windows Adapter V9")]
    [InlineData(6u, "Wintun Userspace Tunnel")]
    [InlineData(6u, "AmneziaWG Tunnel")]
    [InlineData(6u, "OpenVPN Data Channel Offload (VPN)")]
    [InlineData(71u, "sing-box TUN")]
    public void IsVpnAdapter_KnowsTheVpnAdapters(uint ianaType, string? description) =>
        WindowsConnectionCostSource.IsVpnAdapter(ianaType, description).Should().BeTrue();

    [Theory]
    [InlineData(6u, "Intel(R) Ethernet Connection I219-V")]
    [InlineData(71u, "Intel(R) Wi-Fi 6 AX201 160MHz")]
    [InlineData(6u, "Realtek PCIe GbE Family Controller")]
    [InlineData(6u, "Startech USB adapter")]
    [InlineData(243u, "Remote NDIS based Internet Sharing Device")]
    [InlineData(71u, null)]
    public void IsVpnAdapter_LeavesOrdinaryAdaptersAlone(uint ianaType, string? description) =>
        WindowsConnectionCostSource.IsVpnAdapter(ianaType, description).Should().BeFalse();

    [Fact]
    public void GetConnections_ReadsThisMachinesNetworks() {
        using var source = new WindowsConnectionCostSource();

        var read = () => source.GetConnections();

        var connections = read.Should().NotThrow().Which;
        connections.Should().OnlyContain(connection => connection.Name != null);

        // An empty list would pass the line above on every machine; a machine with a network has one to read.
        Assert.SkipWhen(!NetworkInterface.GetIsNetworkAvailable(), "This machine has no network connected.");
        connections.Should().NotBeEmpty();
        connections.Should().Contain(connection => connection.HasInternetAccess || Enum.IsDefined(connection.CostType),
            "each network Windows reports has a cost type it knows");
    }
}
