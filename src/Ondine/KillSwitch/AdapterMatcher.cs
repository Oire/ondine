namespace Oire.Ondine.KillSwitch;

/// <summary>Finds the adapter the user chose among the adapters there are now.</summary>
internal static class AdapterMatcher {
    /// <summary>
    /// The adapter named <paramref name="name"/> exactly, or else the one with <paramref name="id"/>, or null.
    /// The name comes first because the PPP adapters of the VPN built into Windows can get a new Id on each
    /// connection while their name stays the same.
    /// </summary>
    public static AdapterInfo? Find(IEnumerable<AdapterInfo> adapters, string? name, string? id) {
        ArgumentNullException.ThrowIfNull(adapters);
        var list = adapters as IReadOnlyCollection<AdapterInfo> ?? [.. adapters];

        if (!String.IsNullOrEmpty(name)
            && list.FirstOrDefault(adapter => String.Equals(adapter.Name, name, StringComparison.Ordinal)) is { } named) {
            return named;
        }

        if (!String.IsNullOrEmpty(id)) {
            return list.FirstOrDefault(adapter => String.Equals(adapter.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }
}
