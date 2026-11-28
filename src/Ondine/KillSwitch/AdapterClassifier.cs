using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace Oire.Ondine.KillSwitch;

/// <summary>
/// Sorts the network adapters for the VPN protection page of Settings: which look like a VPN's, which are system
/// noise nobody would choose, and the order they're listed in. Windows has dozens of adapters (filter drivers, WAN
/// miniports, tunnels for IPv6), and a VPN's is easily lost among them.
/// </summary>
internal static partial class AdapterClassifier {
    /// <summary>
    /// IF_TYPE_PROP_VIRTUAL, which .NET has no name for: virtual adapters such as Wintun, which WireGuard and the TUN
    /// modes of Xray, sing-box and the like use.
    /// </summary>
    internal const NetworkInterfaceType VirtualKind = (NetworkInterfaceType)53;

    /// <summary>
    /// Parts of a name or description that mark an adapter as system noise: Windows' own miniports and tunnels, the
    /// kernel debugger's adapter, Wi-Fi Direct and Bluetooth, and the filter drivers bound to each real adapter.
    /// </summary>
    private static readonly string[] NoiseParts = [
        "WFP", "LightWeight Filter", "QoS Packet Scheduler", "Native MAC Layer", "Filter Driver", "WAN Miniport",
        "Teredo", "ISATAP", "6to4", "IP-HTTPS", "Kernel Debug", "Wi-Fi Direct", "Bluetooth", "Personal Area Network",
    ];

    /// <summary>Parts of a name or description that mark an adapter as a VPN's, anywhere in it.</summary>
    private static readonly string[] VpnParts = [
        "VPN", "WireGuard", "AmneziaWG", "Wintun", "TAP-Windows", "OpenVPN", "sing-box", "Hiddify", "v2ray", "Xray",
        "Outline", "IKEv2", "SSTP", "L2TP", "PPTP",
    ];

    /// <summary>Words that mark an adapter as a VPN's only on their own: "TAP" and "TUN", not "Tunneling".</summary>
    private static readonly string[] VpnWords = ["TAP", "TUN"];

    /// <summary>
    /// Whether <paramref name="adapter"/> is system noise: a filter driver's entry or a duplicate ("Wi-Fi-QoS Packet
    /// Scheduler-0000"), a WAN miniport, Teredo, ISATAP, 6to4, IP-HTTPS, the kernel debugger's adapter, Wi-Fi Direct
    /// or Bluetooth. Such an adapter is noise even when it would otherwise look like a VPN's ("WAN Miniport
    /// (IKEv2)").
    /// </summary>
    public static bool IsNoise(AdapterInfo adapter) {
        ArgumentNullException.ThrowIfNull(adapter);
        return adapter.IsLoopback || Texts(adapter).Any(static text =>
            NumberedDuplicate().IsMatch(text)
            || NoiseParts.Any(part => text.Contains(part, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// Whether <paramref name="adapter"/> looks like a VPN's: a PPP, tunnel or virtual adapter, or one whose name
    /// or description names a VPN, a VPN protocol or a tool with a TUN mode. Noise never does.
    /// </summary>
    public static bool IsLikelyVpn(AdapterInfo adapter) {
        ArgumentNullException.ThrowIfNull(adapter);
        if (IsNoise(adapter)) {
            return false;
        }

        if (adapter.Kind is NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel or VirtualKind) {
            return true;
        }

        return Texts(adapter).Any(static text =>
            VpnParts.Any(part => text.Contains(part, StringComparison.OrdinalIgnoreCase))
            || WordSplitter().Split(text).Any(word => VpnWords.Contains(word, StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// The adapters to list, in order: likely VPNs first, connected before not connected, then the other connected
    /// adapters, then (only with <paramref name="showAll"/>) everything else; each group keeps Windows' order. By
    /// default noise and adapters that are neither connected nor a likely VPN are left out; with
    /// <paramref name="showAll"/>, only the loopback adapter is. <paramref name="keep"/>, the adapter chosen in
    /// Settings, is listed whatever the rules say.
    /// </summary>
    public static IReadOnlyList<AdapterInfo> Arrange(IEnumerable<AdapterInfo> adapters, bool showAll,
        AdapterInfo? keep = null) {
        ArgumentNullException.ThrowIfNull(adapters);
        return [.. adapters
            .Where(adapter => ReferenceEquals(adapter, keep) || (!adapter.IsLoopback && (showAll || IsShown(adapter))))
            .Select(static (adapter, index) => (Adapter: adapter, Index: index, Rank: Rank(adapter)))
            .OrderBy(static entry => entry.Rank)
            .ThenBy(static entry => entry.Index)
            .Select(static entry => entry.Adapter)];
    }

    /// <summary>Whether an adapter is listed by default: a likely VPN, or a connected adapter that isn't noise.</summary>
    private static bool IsShown(AdapterInfo adapter) => IsLikelyVpn(adapter) || (adapter.IsUp && !IsNoise(adapter));

    private static int Rank(AdapterInfo adapter) => (IsLikelyVpn(adapter), adapter.IsUp, IsNoise(adapter)) switch {
        (true, true, _) => 0,
        (true, false, _) => 1,
        (false, true, false) => 2,
        (false, false, false) => 3,
        _ => 4,
    };

    private static IEnumerable<string> Texts(AdapterInfo adapter) => [adapter.Name, adapter.Description];

    /// <summary>
    /// The number Windows ends a filter driver's entry and other duplicates with: "Ethernet-QoS Packet
    /// Scheduler-0000".
    /// </summary>
    [GeneratedRegex(@"-\d{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedDuplicate();

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+", RegexOptions.CultureInvariant)]
    private static partial Regex WordSplitter();
}
