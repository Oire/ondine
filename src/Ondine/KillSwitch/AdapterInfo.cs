using System.Net;
using System.Net.NetworkInformation;

namespace Oire.Ondine.KillSwitch;

/// <summary>One network adapter as the kill switch sees it: what it's called and which addresses it has.</summary>
internal sealed record AdapterInfo {
    /// <summary>The adapter's name, as Windows shows it under Network Connections ("WireGuard Tunnel", "Ethernet").</summary>
    public required string Name { get; init; }

    /// <summary>Windows' Id of the adapter, a GUID in braces.</summary>
    public required string Id { get; init; }

    /// <summary>The driver's description of the adapter ("WireGuard Tunnel", "Intel(R) Ethernet Connection").</summary>
    public string Description { get; init; } = "";

    /// <summary>What kind of adapter it is; loopback adapters are listed, but marked by this.</summary>
    public NetworkInterfaceType Kind { get; init; }

    /// <summary>Whether the adapter is up. Adapters that are down are listed too.</summary>
    public bool IsUp { get; init; }

    /// <summary>The adapter's IPv4 address, or null when it has none.</summary>
    public IPAddress? IPv4 { get; init; }

    /// <summary>
    /// The adapter's IPv6 address: only a global unicast (2000::/3) or unique-local (fc00::/7) one that isn't
    /// temporary, or null.
    /// </summary>
    public IPAddress? IPv6 { get; init; }

    /// <summary>Whether this is the loopback adapter.</summary>
    public bool IsLoopback => Kind == NetworkInterfaceType.Loopback;
}
