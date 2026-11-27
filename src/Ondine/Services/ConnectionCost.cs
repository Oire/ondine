using Windows.Networking.Connectivity;

namespace Oire.Ondine.Services;

/// <summary>
/// One connected network as Windows describes its cost: what <see cref="MeteredNetworkService"/> decides from.
/// </summary>
internal sealed record ConnectionCost {
    /// <summary>The network's name, for the log.</summary>
    public string Name { get; init; } = "";

    /// <summary>
    /// Whether it's a VPN's connection. Its cost says nothing about the link underneath, so it's ignored.
    /// </summary>
    public bool IsVpn { get; init; }

    /// <summary>Whether it reaches the internet; one that doesn't is ignored.</summary>
    public bool HasInternetAccess { get; init; } = true;

    /// <summary>How the network is charged: Fixed and Variable are metered.</summary>
    public NetworkCostType CostType { get; init; } = NetworkCostType.Unrestricted;

    /// <summary>Whether it's roaming, which counts as metered.</summary>
    public bool IsRoaming { get; init; }

    /// <summary>Whether it's over its data limit, which counts as metered.</summary>
    public bool IsOverDataLimit { get; init; }
}
