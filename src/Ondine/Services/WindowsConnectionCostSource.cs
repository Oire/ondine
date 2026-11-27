using System.Net.NetworkInformation;
using Serilog;
using Windows.Networking.Connectivity;
using WinRTNetworkInformation = Windows.Networking.Connectivity.NetworkInformation;

namespace Oire.Ondine.Services;

/// <summary>
/// The connected networks' costs as Windows reports them, through
/// <see cref="WinRTNetworkInformation.GetConnectionProfiles"/>, and a <see cref="Changed"/> event from
/// <see cref="WinRTNetworkInformation.NetworkStatusChanged"/>.
/// </summary>
/// <remarks>
/// Windows doesn't say which connection is a VPN's, so <see cref="IsVpnAdapter"/> tells them apart by the adapter:
/// PPP (the VPN built into Windows), tunnel and virtual adapters (WireGuard and the TUN modes of Xray, sing-box and
/// the like), and adapters whose description names a VPN, such as OpenVPN's TAP adapter.
/// </remarks>
internal sealed class WindowsConnectionCostSource: IConnectionCostSource, IDisposable {
    /// <summary>IF_TYPE_PPP: the VPN built into Windows.</summary>
    internal const uint PppInterfaceType = 23;

    /// <summary>IF_TYPE_PROP_VIRTUAL: virtual adapters such as Wintun, which WireGuard and TUN modes use.</summary>
    internal const uint VirtualInterfaceType = 53;

    /// <summary>IF_TYPE_TUNNEL.</summary>
    internal const uint TunnelInterfaceType = 131;

    private static readonly ILogger Logger = Log.ForContext<WindowsConnectionCostSource>();

    /// <summary>Words in an adapter's description that mark it as a VPN's.</summary>
    private static readonly string[] VpnWords = ["vpn", "tap", "tun", "wintun", "wireguard", "amneziawg", "tunnel"];

    public WindowsConnectionCostSource() {
        WinRTNetworkInformation.NetworkStatusChanged += OnNetworkStatusChanged;
    }

    public event EventHandler? Changed;

    public IReadOnlyList<ConnectionCost> GetConnections() {
        var descriptions = AdapterDescriptions();
        var connections = new List<ConnectionCost>();

        foreach (var profile in WinRTNetworkInformation.GetConnectionProfiles()) {
            try {
                var level = profile.GetNetworkConnectivityLevel();

                if (level == NetworkConnectivityLevel.None) {
                    continue;
                }

                var cost = profile.GetConnectionCost();
                var adapter = profile.NetworkAdapter;
                var description = adapter is not null && descriptions.TryGetValue(adapter.NetworkAdapterId, out var text)
                    ? text
                    : null;

                connections.Add(new ConnectionCost {
                    Name = profile.ProfileName ?? "",
                    IsVpn = adapter is not null && IsVpnAdapter(adapter.IanaInterfaceType, description),
                    HasInternetAccess = level == NetworkConnectivityLevel.InternetAccess,
                    CostType = cost.NetworkCostType,
                    IsRoaming = cost.Roaming,
                    IsOverDataLimit = cost.OverDataLimit,
                });
            } catch (Exception ex) when (ex is not OutOfMemoryException) {
                Logger.Warning(ex, "The cost of the network {Name} couldn't be read", profile.ProfileName);
            }
        }

        return connections;
    }

    public void Dispose() => WinRTNetworkInformation.NetworkStatusChanged -= OnNetworkStatusChanged;

    /// <summary>
    /// Whether an adapter is a VPN's, from its IANA interface type and its description.
    /// </summary>
    internal static bool IsVpnAdapter(uint ianaInterfaceType, string? description) {
        if (ianaInterfaceType is PppInterfaceType or VirtualInterfaceType or TunnelInterfaceType) {
            return true;
        }

        if (String.IsNullOrWhiteSpace(description)) {
            return false;
        }

        var words = description.Split(
            [' ', '-', '_', '(', ')', '[', ']', '/', ',', '.'],
            StringSplitOptions.RemoveEmptyEntries
        );
        return words.Any(word => VpnWords.Contains(word, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The description of each adapter, by its Id.</summary>
    private static Dictionary<Guid, string> AdapterDescriptions() {
        var descriptions = new Dictionary<Guid, string>();

        try {
            foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces()) {
                if (Guid.TryParse(networkInterface.Id, out var id)) {
                    descriptions[id] = networkInterface.Description;
                }
            }
        } catch (NetworkInformationException ex) {
            Logger.Warning(ex, "The network adapters couldn't be read");
        }

        return descriptions;
    }

    private void OnNetworkStatusChanged(object sender) => Changed?.Invoke(this, EventArgs.Empty);
}
