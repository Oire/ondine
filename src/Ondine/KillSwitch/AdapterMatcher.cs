using System.Net.NetworkInformation;

namespace Oire.Ondine.KillSwitch;

/// <summary>Finds the adapter the user chose among the adapters there are now.</summary>
internal static class AdapterMatcher {
    /// <summary>
    /// The adapter with <paramref name="id"/>, or null. Without an adapter of that Id, the one named
    /// <paramref name="name"/> exactly is taken only when it's a PPP adapter, or when no Id was stored at all.
    /// </summary>
    /// <remarks>
    /// The PPP adapters of the VPN built into Windows can get a new Id on each connection while their name stays the
    /// same. Any other adapter that has the name under another Id is a different adapter: Windows gives names such as
    /// "Ethernet 3" to the next new adapter once the old one is gone, and binding to it would send the torrents
    /// outside the VPN.
    /// </remarks>
    public static AdapterInfo? Find(IEnumerable<AdapterInfo> adapters, string? name, string? id) {
        ArgumentNullException.ThrowIfNull(adapters);
        var list = adapters as IReadOnlyCollection<AdapterInfo> ?? [.. adapters];
        var identified = String.IsNullOrEmpty(id)
            ? null
            : list.FirstOrDefault(adapter => String.Equals(adapter.Id, id, StringComparison.OrdinalIgnoreCase));

        if (identified is not null) {
            return identified;
        }

        var named = String.IsNullOrEmpty(name)
            ? null
            : list.FirstOrDefault(adapter => String.Equals(adapter.Name, name, StringComparison.Ordinal));

        if (named is null) {
            return null;
        }

        return String.IsNullOrEmpty(id) || named.Kind == NetworkInterfaceType.Ppp ? named : null;
    }
}
