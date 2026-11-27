namespace Oire.Ondine.KillSwitch;

/// <summary>Where the kill switch reads the network adapters from; tests use a fake.</summary>
internal interface INetworkSource {
    /// <summary>
    /// Raised when an address or the network's availability may have changed, on a thread-pool thread. The
    /// kill switch checks again; the event says nothing about what changed.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>Every adapter there is now, loopback and those that are down included.</summary>
    IReadOnlyList<AdapterInfo> GetAdapters();
}
