using System.Net;
using System.Net.NetworkInformation;
using Oire.Ondine.KillSwitch;

namespace Oire.Ondine.Tests.KillSwitch;

/// <summary>Adapters a test sets by hand, and a <see cref="Changed"/> event it raises when it wants.</summary>
internal sealed class FakeNetworkSource: INetworkSource {
    private readonly Lock _lock = new();
    private AdapterInfo[] _adapters = [];

    public event EventHandler? Changed;

    /// <summary>Thrown by every read of the adapters while set.</summary>
    public Exception? Failure { get; set; }

    public IReadOnlyList<AdapterInfo> GetAdapters() {
        lock (_lock) {
            if (Failure is { } failure) {
                throw failure;
            }

            return _adapters;
        }
    }

    /// <summary>
    /// Puts <paramref name="adapters"/> in place of the adapters there were, without raising <see cref="Changed"/>.
    /// </summary>
    public void Set(params AdapterInfo[] adapters) {
        lock (_lock) {
            _adapters = adapters;
        }
    }

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>An adapter with the addresses given, up unless <paramref name="up"/> says otherwise.</summary>
    public static AdapterInfo Adapter(
        string name,
        string? ipv4,
        string? ipv6 = null,
        string? id = null,
        bool up = true
    ) => new() {
        Name = name,
        Id = id ?? "{" + name + "}",
        Description = name + " adapter",
        Kind = NetworkInterfaceType.Unknown,
        IsUp = up,
        IPv4 = ipv4 is null ? null : IPAddress.Parse(ipv4),
        IPv6 = ipv6 is null ? null : IPAddress.Parse(ipv6),
    };
}
