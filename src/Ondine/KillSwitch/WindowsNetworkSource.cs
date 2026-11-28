using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Oire.Ondine.Engine.Binding;
using Serilog;

namespace Oire.Ondine.KillSwitch;

/// <summary>
/// The adapters Windows has, read through <see cref="NetworkInterface.GetAllNetworkInterfaces"/> without the filter
/// drivers' entries (<see cref="InterfaceTable"/>), and a <see cref="Changed"/> event from <see cref="NetworkChange"/>.
/// </summary>
internal sealed class WindowsNetworkSource: INetworkSource, IDisposable {
    private static readonly ILogger Logger = Log.ForContext<WindowsNetworkSource>();

    public WindowsNetworkSource() {
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
    }

    public event EventHandler? Changed;

    public IReadOnlyList<AdapterInfo> GetAdapters() {
        NetworkInterface[] interfaces;

        try {
            interfaces = NetworkInterface.GetAllNetworkInterfaces();
        } catch (NetworkInformationException ex) {
            // No adapters means the kill switch blocks: failing closed.
            Logger.Warning(ex, "The network adapters couldn't be read");
            return [];
        }

        var adapters = new List<AdapterInfo>(interfaces.Length);
        var filters = FilterIds();

        foreach (var networkInterface in interfaces) {
            if (IsFilter(networkInterface.Id, filters)) {
                continue;
            }

            try {
                adapters.Add(Describe(networkInterface));
            } catch (NetworkInformationException ex) {
                Logger.Warning(ex, "The adapter {Name} couldn't be read", networkInterface.Name);
            }
        }

        return adapters;
    }

    public void Dispose() {
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
    }

    /// <summary>Whether the interface with <paramref name="id"/> ("{GUID}") is a filter driver's entry.</summary>
    internal static bool IsFilter(string id, IReadOnlySet<Guid> filters) =>
        Guid.TryParse(id, out var guid) && filters.Contains(guid);

    /// <summary>
    /// The filter drivers' entries; none when Windows can't say, so every interface .NET lists stays, as before.
    /// </summary>
    private static IReadOnlySet<Guid> FilterIds() {
        try {
            return InterfaceTable.FilterIds();
        } catch (Win32Exception ex) {
            Logger.Warning(ex, "Windows' interface table couldn't be read; filter drivers stay in the adapter list");
            return new HashSet<Guid>();
        }
    }

    /// <summary>The addresses the kill switch may bind to, from all of one adapter's unicast addresses.</summary>
    internal static (IPAddress? IPv4, IPAddress? IPv6) ChooseAddresses(
        IEnumerable<(IPAddress Address, SuffixOrigin Suffix)> addresses
    ) {
        var list = addresses.ToArray();
        return (ChooseIPv4(list.Select(pair => pair.Address)), ChooseIPv6(list));
    }

    /// <summary>
    /// The first IPv4 address that isn't link-local (169.254.0.0/16). Windows gives that one to an adapter
    /// whose VPN hasn't handed out an address, and it would only look like protection.
    /// </summary>
    internal static IPAddress? ChooseIPv4(IEnumerable<IPAddress> addresses) => addresses.FirstOrDefault(address =>
        address.AddressFamily == AddressFamily.InterNetwork && !IsLinkLocalIPv4(address)
    );

    /// <summary>
    /// A global unicast IPv6 address, or else a unique-local one, that isn't temporary: temporary addresses
    /// (<see cref="SuffixOrigin.Random"/>) come and go, and a change of address stops every torrent.
    /// </summary>
    internal static IPAddress? ChooseIPv6(IEnumerable<(IPAddress Address, SuffixOrigin Suffix)> addresses) {
        var candidates = addresses
            .Where(pair => pair.Address.AddressFamily == AddressFamily.InterNetworkV6 && pair.Suffix != SuffixOrigin.Random)
            .Select(pair => pair.Address)
            .ToArray();

        return candidates.FirstOrDefault(BindAddress.IsGlobalUnicast)
            ?? candidates.FirstOrDefault(BindAddress.IsUniqueLocal);
    }

    private static AdapterInfo Describe(NetworkInterface networkInterface) {
        var unicast = networkInterface.GetIPProperties().UnicastAddresses
            .Select(address => (address.Address, address.SuffixOrigin));
        var (ipv4, ipv6) = ChooseAddresses(unicast);

        return new AdapterInfo {
            Name = networkInterface.Name,
            Id = networkInterface.Id,
            Description = networkInterface.Description,
            Kind = networkInterface.NetworkInterfaceType,
            IsUp = networkInterface.OperationalStatus == OperationalStatus.Up,
            IPv4 = ipv4,
            IPv6 = ipv6,
        };
    }

    private static bool IsLinkLocalIPv4(IPAddress address) {
        var bytes = address.GetAddressBytes();
        return bytes[0] == 169 && bytes[1] == 254;
    }

    private void OnNetworkChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
