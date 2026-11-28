using System.Net;
using System.Net.NetworkInformation;
using AwesomeAssertions;
using Oire.Ondine.KillSwitch;

namespace Oire.Ondine.Tests.KillSwitch;

/// <summary>
/// Which adapters the VPN protection page lists, and in what order, over adapter lists as Windows gives them: a
/// laptop with Hyper-V, WSL and dozens of filter drivers' entries, and the VPN apps people use.
/// </summary>
public sealed class AdapterClassifierTests {
    private const NetworkInterfaceType Virtual = AdapterClassifier.VirtualKind;

    private static AdapterInfo A(string name, string description, NetworkInterfaceType kind, bool up,
        string? ipv4 = null) => new() {
            Name = name,
            Id = "{" + name + "}",
            Description = description,
            Kind = kind,
            IsUp = up,
            IPv4 = ipv4 is null ? null : IPAddress.Parse(ipv4),
        };

    /// <summary>A real Windows 11 laptop's list, as .NET reads it, with a WireGuard-based VPN app connected.</summary>
    private static List<AdapterInfo> OwnersLaptop() {
        List<AdapterInfo> adapters = [
            A("Ethernet", "Intel(R) Ethernet Connection (16) I219-LM", NetworkInterfaceType.Ethernet, false),
            A("Local Area Connection* 9", "Microsoft Wi-Fi Direct Virtual Adapter", NetworkInterfaceType.Wireless80211,
                false),
            A("Local Area Connection* 10", "Microsoft Wi-Fi Direct Virtual Adapter #2",
                NetworkInterfaceType.Wireless80211, false),
            A("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", NetworkInterfaceType.Wireless80211, true, "192.168.1.20"),
            A("Loopback Pseudo-Interface 1", "Software Loopback Interface 1", NetworkInterfaceType.Loopback, true,
                "127.0.0.1"),
            A("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, true,
                "172.20.0.1"),
            A("vEthernet (WSL (Hyper-V firewall))", "Hyper-V Virtual Ethernet Adapter #2", NetworkInterfaceType.Ethernet,
                true, "172.30.0.1"),
            A("BlancVPN", "BlancVPN WireGuard", Virtual, true, "10.66.0.2"),
            A("Ethernet (Kernel Debugger)", "Microsoft Kernel Debug Network Adapter", NetworkInterfaceType.Ethernet,
                false),
            A("vSwitch (Default Switch)", "Hyper-V Virtual Switch Extension Adapter", NetworkInterfaceType.Ethernet,
                false),
            A("Local Area Connection* 6", "WAN Miniport (IP)", NetworkInterfaceType.Ethernet, false),
            A("Local Area Connection* 7", "WAN Miniport (IPv6)", NetworkInterfaceType.Ethernet, false),
            A("Local Area Connection* 8", "WAN Miniport (Network Monitor)", NetworkInterfaceType.Ethernet, false),
            A("Local Area Connection* 5", "WAN Miniport (PPPOE)", NetworkInterfaceType.Ppp, false),
            A("Bluetooth Network Connection", "Bluetooth Device (Personal Area Network)", NetworkInterfaceType.Ethernet,
                false),
            A("Teredo Tunneling Pseudo-Interface", "Microsoft Teredo Tunneling Adapter", NetworkInterfaceType.Tunnel,
                false),
            A("Microsoft IP-HTTPS Platform Interface", "Microsoft IP-HTTPS Platform Adapter",
                NetworkInterfaceType.Tunnel, false),
            A("6to4 Adapter", "Microsoft 6to4 Adapter", NetworkInterfaceType.Tunnel, false),
            A("isatap.{4F2C}", "Microsoft ISATAP Adapter", NetworkInterfaceType.Tunnel, false),
            A("Local Area Connection* 1", "WAN Miniport (SSTP)", NetworkInterfaceType.Tunnel, false),
            A("Local Area Connection* 2", "WAN Miniport (IKEv2)", NetworkInterfaceType.Tunnel, false),
            A("Local Area Connection* 3", "WAN Miniport (L2TP)", NetworkInterfaceType.Tunnel, false),
            A("Local Area Connection* 4", "WAN Miniport (PPTP)", NetworkInterfaceType.Tunnel, false),
        ];

        // Every filter driver bound to every adapter, as .NET lists them when Windows' table can't be read.
        string[] filters = [
            "WFP Native MAC Layer LightWeight Filter", "QoS Packet Scheduler", "WFP 802.3 MAC Layer LightWeight Filter",
            "Native WiFi Filter Driver", "Virtual WiFi Filter Driver",
        ];
        foreach (var (name, description, kind) in new[] {
            ("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", NetworkInterfaceType.Wireless80211),
            ("Ethernet", "Intel(R) Ethernet Connection (16) I219-LM", NetworkInterfaceType.Ethernet),
            ("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet),
            ("Local Area Connection* 9", "Microsoft Wi-Fi Direct Virtual Adapter", NetworkInterfaceType.Wireless80211),
            ("Local Area Connection* 10", "Microsoft Wi-Fi Direct Virtual Adapter #2",
                NetworkInterfaceType.Wireless80211),
            ("BlancVPN", "BlancVPN WireGuard", NetworkInterfaceType.Ethernet),
        }) {
            foreach (var filter in filters) {
                adapters.Add(A($"{name}-{filter}-0000", $"{description}-{filter}-0000", kind, false));
            }
        }

        adapters.Add(A("vSwitch (Default Switch)-Hyper-V Virtual Switch Extension Filter-0000",
            "Hyper-V Virtual Switch Extension Adapter-Hyper-V Virtual Switch Extension Filter-0000",
            NetworkInterfaceType.Ethernet, false));
        return adapters;
    }

    private static IEnumerable<string> Names(IEnumerable<AdapterInfo> adapters) =>
        adapters.Select(static adapter => adapter.Name);

    [Fact]
    public void OnTheOwnersLaptop_TheVpnComesFirst_ThenTheConnectedAdapters_AndNothingElse() {
        var adapters = OwnersLaptop();
        adapters.Should().HaveCountGreaterThan(50, "the sample is as long as the real list");

        var listed = AdapterClassifier.Arrange(adapters, showAll: false);

        Names(listed).Should().Equal(
            "BlancVPN",
            "Wi-Fi",
            "vEthernet (Default Switch)",
            "vEthernet (WSL (Hyper-V firewall))");
    }

    [Fact]
    public void ShowAll_ListsEveryAdapterButLoopback_LikelyVpnsAndConnectedOnesFirst() {
        var adapters = OwnersLaptop();

        var listed = AdapterClassifier.Arrange(adapters, showAll: true);

        listed.Should().HaveCount(adapters.Count - 1);
        listed.Should().NotContain(static adapter => adapter.IsLoopback);
        Names(listed.Take(4)).Should().Equal(
            "BlancVPN", "Wi-Fi", "vEthernet (Default Switch)", "vEthernet (WSL (Hyper-V firewall))");
        listed[4].Name.Should().Be("Ethernet", "an adapter that isn't noise comes before the noise");
    }

    [Fact]
    public void LikelyVpns_ComeFirst_ConnectedBeforeDisconnected_EachInWindowsOrder() {
        List<AdapterInfo> adapters = [
            A("Ethernet", "Realtek PCIe GbE Family Controller", NetworkInterfaceType.Ethernet, true, "192.168.0.5"),
            A("OpenVPN Data Channel Offload", "OpenVPN Data Channel Offload", NetworkInterfaceType.Ethernet, false),
            A("Proton VPN", "WireGuard Tunnel", Virtual, true, "10.2.0.2"),
            A("Local Area Connection", "TAP-Windows Adapter V9", NetworkInterfaceType.Ethernet, false),
            // The VPN built into Windows, connected: a PPP adapter named and described after the connection.
            A("Office VPN", "Office VPN", NetworkInterfaceType.Ppp, true, "10.10.0.4"),
            A("Wi-Fi", "Intel(R) Wi-Fi 6 AX201 160MHz", NetworkInterfaceType.Wireless80211, false),
        ];

        Names(AdapterClassifier.Arrange(adapters, showAll: false)).Should().Equal(
            "Proton VPN", "Office VPN", "OpenVPN Data Channel Offload", "Local Area Connection", "Ethernet");
    }

    [Theory]
    [InlineData("BlancVPN", "BlancVPN WireGuard", NetworkInterfaceType.Ethernet)]
    [InlineData("wg0", "WireGuard Tunnel", NetworkInterfaceType.Ethernet)]
    [InlineData("amnezia", "AmneziaWG Tunnel", NetworkInterfaceType.Ethernet)]
    [InlineData("tun0", "Wintun Userspace Tunnel", NetworkInterfaceType.Ethernet)]
    [InlineData("Local Area Connection 2", "TAP-Windows Adapter V9", NetworkInterfaceType.Ethernet)]
    [InlineData("OpenVPN Connect DCO Adapter", "OpenVPN Data Channel Offload", NetworkInterfaceType.Ethernet)]
    [InlineData("singbox_tun", "sing-box", NetworkInterfaceType.Ethernet)]
    [InlineData("HiddifyTunnel", "Hiddify", NetworkInterfaceType.Ethernet)]
    [InlineData("v2rayN-tun", "v2rayN", NetworkInterfaceType.Ethernet)]
    [InlineData("xray0", "Xray TUN", NetworkInterfaceType.Ethernet)]
    [InlineData("outline-tap0", "Outline", NetworkInterfaceType.Ethernet)]
    [InlineData("Ethernet 3", "Some adapter TUN", NetworkInterfaceType.Ethernet)]
    [InlineData("Ethernet 4", "My TAP adapter", NetworkInterfaceType.Ethernet)]
    [InlineData("Work", "Microsoft IKEv2 connection", NetworkInterfaceType.Ethernet)]
    [InlineData("Office", "WAN connection", NetworkInterfaceType.Ppp)]
    [InlineData("Tunnel", "Some tunnel", NetworkInterfaceType.Tunnel)]
    [InlineData("Virtual", "Virtual adapter", Virtual)]
    public void TheseAdapters_LookLikeAVpn(string name, string description, NetworkInterfaceType kind) {
        AdapterClassifier.IsLikelyVpn(A(name, description, kind, false)).Should().BeTrue();
        AdapterClassifier.IsNoise(A(name, description, kind, false)).Should().BeFalse();
    }

    [Theory]
    [InlineData("Ethernet", "Realtek PCIe GbE Family Controller", NetworkInterfaceType.Ethernet)]
    [InlineData("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", NetworkInterfaceType.Wireless80211)]
    [InlineData("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet)]
    [InlineData("Startup", "Tunable adapter", NetworkInterfaceType.Ethernet)]
    public void TheseAdapters_DoNotLookLikeAVpn(string name, string description, NetworkInterfaceType kind) {
        AdapterClassifier.IsLikelyVpn(A(name, description, kind, true)).Should().BeFalse();
    }

    [Theory]
    [InlineData("Wi-Fi-QoS Packet Scheduler-0000", "Intel(R) Wi-Fi 6E-QoS Packet Scheduler-0000")]
    [InlineData("Ethernet-WFP Native MAC Layer LightWeight Filter-0000", "Intel-WFP Native MAC Layer-0000")]
    [InlineData("BlancVPN-WFP 802.3 MAC Layer LightWeight Filter-0000", "BlancVPN WireGuard-WFP 802.3 MAC Layer-0000")]
    [InlineData("Some adapter-0001", "Some adapter")]
    [InlineData("Local Area Connection* 2", "WAN Miniport (IKEv2)")]
    [InlineData("Local Area Connection* 1", "WAN Miniport (SSTP)")]
    [InlineData("Teredo Tunneling Pseudo-Interface", "Microsoft Teredo Tunneling Adapter")]
    [InlineData("isatap.{4F2C}", "Microsoft ISATAP Adapter")]
    [InlineData("6to4 Adapter", "Microsoft 6to4 Adapter")]
    [InlineData("Microsoft IP-HTTPS Platform Interface", "Microsoft IP-HTTPS Platform Adapter")]
    [InlineData("Ethernet (Kernel Debugger)", "Microsoft Kernel Debug Network Adapter")]
    [InlineData("Local Area Connection* 9", "Microsoft Wi-Fi Direct Virtual Adapter")]
    [InlineData("Bluetooth Network Connection", "Bluetooth Device (Personal Area Network)")]
    [InlineData("Network 4", "Personal Area Network adapter")]
    public void TheseAdapters_AreNoise_AndNeverAVpn(string name, string description) {
        var adapter = A(name, description, NetworkInterfaceType.Tunnel, true, "10.0.0.1");

        AdapterClassifier.IsNoise(adapter).Should().BeTrue();
        AdapterClassifier.IsLikelyVpn(adapter).Should().BeFalse("noise is never a likely VPN, even a connected tunnel");
        AdapterClassifier.Arrange([adapter], showAll: false).Should().BeEmpty();
        AdapterClassifier.Arrange([adapter], showAll: true).Should().ContainSingle();
    }

    [Fact]
    public void HyperV_IsListed_OnlyWhileConnected() {
        var connected = A("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet,
            true);
        var down = connected with { Name = "vEthernet (External)", Id = "{external}", IsUp = false };

        Names(AdapterClassifier.Arrange([connected, down], showAll: false)).Should().Equal("vEthernet (Default Switch)");
    }

    [Fact]
    public void TheChosenAdapter_IsListed_EvenWhenTheRulesHideIt() {
        var adapters = OwnersLaptop();
        var chosen = adapters.Single(static adapter => adapter.Name == "Ethernet");
        var noise = adapters.Single(static adapter => adapter.Name == "Local Area Connection* 2");

        Names(AdapterClassifier.Arrange(adapters, showAll: false, keep: chosen)).Should().Equal(
            "BlancVPN", "Wi-Fi", "vEthernet (Default Switch)", "vEthernet (WSL (Hyper-V firewall))", "Ethernet");
        Names(AdapterClassifier.Arrange(adapters, showAll: false, keep: noise)).Should().EndWith("Local Area Connection* 2");
    }

    [Fact]
    public void NoAdapters_ListNothing() {
        AdapterClassifier.Arrange([], showAll: false).Should().BeEmpty();
        AdapterClassifier.Arrange([], showAll: true).Should().BeEmpty();
    }

    [Fact]
    public void LoopbackAlone_IsNeverListed_ButNoiseIsWithShowAll() {
        var loopback = A("Loopback Pseudo-Interface 1", "Software Loopback Interface 1", NetworkInterfaceType.Loopback,
            true, "127.0.0.1");

        AdapterClassifier.Arrange([loopback], showAll: true).Should().BeEmpty();
        AdapterClassifier.IsNoise(loopback).Should().BeTrue();
    }

    [Fact]
    public void NullArguments_AreRefused() {
        FluentActions.Invoking(static () => AdapterClassifier.Arrange(null!, showAll: false))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(static () => AdapterClassifier.IsNoise(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(static () => AdapterClassifier.IsLikelyVpn(null!))
            .Should().Throw<ArgumentNullException>();
    }
}
