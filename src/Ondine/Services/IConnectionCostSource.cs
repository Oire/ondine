namespace Oire.Ondine.Services;

/// <summary>Where <see cref="MeteredNetworkService"/> reads the connected networks' costs from; tests use a fake.</summary>
internal interface IConnectionCostSource {
    /// <summary>
    /// Raised when a network or its cost may have changed, on a thread-pool thread. The service checks again;
    /// the event says nothing about what changed.
    /// </summary>
    event EventHandler? Changed;

    /// <summary>Every connected network, VPN ones and those without internet access included.</summary>
    IReadOnlyList<ConnectionCost> GetConnections();
}
