using Oire.Ondine.Services;
using NetworkCostType = Windows.Networking.Connectivity.NetworkCostType;

namespace Oire.Ondine.Tests.Services;

/// <summary>Networks a test sets by hand, and a <see cref="Changed"/> event it raises when it wants.</summary>
internal sealed class FakeConnectionCostSource: IConnectionCostSource {
    private readonly Lock _lock = new();
    private ConnectionCost[] _connections = [Wifi(NetworkCostType.Unrestricted)];

    public event EventHandler? Changed;

    /// <summary>When set, <see cref="GetConnections"/> throws it, as Windows may when it can't say.</summary>
    public Exception? Failure { get; set; }

    public IReadOnlyList<ConnectionCost> GetConnections() {
        lock (_lock) {
            return Failure is { } failure ? throw failure : _connections;
        }
    }

    /// <summary>
    /// Puts <paramref name="connections"/> in place of the networks there were, without raising <see cref="Changed"/>.
    /// </summary>
    public void Set(params ConnectionCost[] connections) {
        lock (_lock) {
            _connections = connections;
        }
    }

    /// <summary>Puts <paramref name="connections"/> in place and raises <see cref="Changed"/>.</summary>
    public void Change(params ConnectionCost[] connections) {
        Set(connections);
        RaiseChanged();
    }

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>A Wi-Fi network that reaches the internet, with <paramref name="cost"/>.</summary>
    public static ConnectionCost Wifi(NetworkCostType cost) => new() { Name = "Wi-Fi", CostType = cost };

    /// <summary>A metered Wi-Fi network.</summary>
    public static ConnectionCost MeteredWifi() => Wifi(NetworkCostType.Fixed);

    /// <summary>An unmetered Wi-Fi network.</summary>
    public static ConnectionCost FreeWifi() => Wifi(NetworkCostType.Unrestricted);

    /// <summary>A VPN's connection with <paramref name="cost"/>.</summary>
    public static ConnectionCost Vpn(NetworkCostType cost) => new() { Name = "WireGuard", IsVpn = true, CostType = cost };
}
