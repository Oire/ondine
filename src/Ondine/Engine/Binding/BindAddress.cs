using System.Net;
using System.Net.Sockets;

namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// The address every engine socket binds to, decided at the moment each socket is opened. One instance
/// is shared by every socket creator the engine has, and the kill switch changes it.
/// </summary>
/// <remarks>
/// Create it with <see cref="CreateFor"/> before the engine is built, so with the kill switch on there
/// is never a moment of "any address". All members are thread-safe.
/// </remarks>
internal sealed class BindAddress {
    private readonly Lock _lock = new();
    private BindMode _mode;
    private IPAddress? _ipv4;
    private IPAddress? _ipv6;

    private BindAddress(BindMode mode) => _mode = mode;

    /// <summary>
    /// Raised after every change of mode or address, on the thread that made the change, outside the
    /// holder's lock.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>The current mode.</summary>
    public BindMode Mode {
        get {
            lock (_lock) {
                return _mode;
            }
        }
    }

    /// <summary>The bound IPv4 address, or null unless the mode is <see cref="BindMode.Bound"/>.</summary>
    public IPAddress? IPv4 {
        get {
            lock (_lock) {
                return _ipv4;
            }
        }
    }

    /// <summary>The bound IPv6 address, or null when there is none or the mode is not bound.</summary>
    public IPAddress? IPv6 {
        get {
            lock (_lock) {
                return _ipv6;
            }
        }
    }

    /// <summary>The mode and both addresses, read together.</summary>
    public (BindMode Mode, IPAddress? IPv4, IPAddress? IPv6) Snapshot() {
        lock (_lock) {
            return (_mode, _ipv4, _ipv6);
        }
    }

    /// <summary>
    /// The starting state: <see cref="BindMode.Blocked"/> when the kill switch is enabled in settings,
    /// <see cref="BindMode.Any"/> otherwise.
    /// </summary>
    public static BindAddress CreateFor(bool killSwitchEnabled) =>
        new(killSwitchEnabled ? BindMode.Blocked : BindMode.Any);

    /// <summary>
    /// The address to bind a socket of <paramref name="family"/> to: <see cref="IPAddress.Any"/> or
    /// <see cref="IPAddress.IPv6Any"/> in <see cref="BindMode.Any"/>, the adapter's address when bound.
    /// </summary>
    /// <exception cref="BindingUnavailableException">
    /// The mode is <see cref="BindMode.Blocked"/>, or it is bound and has no address of that family.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The family is neither IPv4 nor IPv6.</exception>
    public IPAddress For(AddressFamily family) {
        lock (_lock) {
            ThrowIfBlockedLocked();

            return (_mode, family) switch {
                (BindMode.Any, AddressFamily.InterNetwork) => IPAddress.Any,
                (BindMode.Any, AddressFamily.InterNetworkV6) => IPAddress.IPv6Any,
                (BindMode.Bound, AddressFamily.InterNetwork) => _ipv4!,
                (BindMode.Bound, AddressFamily.InterNetworkV6) => _ipv6
                    ?? throw new BindingUnavailableException("The VPN adapter has no IPv6 address."),
                _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Only IPv4 and IPv6 can be bound."),
            };
        }
    }

    /// <summary>Throws when the mode is <see cref="BindMode.Blocked"/>.</summary>
    /// <exception cref="BindingUnavailableException">The mode is <see cref="BindMode.Blocked"/>.</exception>
    public void ThrowIfBlocked() {
        lock (_lock) {
            ThrowIfBlockedLocked();
        }
    }

    /// <summary>Lets sockets use any address: the kill switch is off.</summary>
    public void SetAny() => Update(BindMode.Any, null, null);

    /// <summary>Blocks every new socket: the kill switch is on and the VPN is not usable.</summary>
    public void SetBlocked() => Update(BindMode.Blocked, null, null);

    /// <summary>Binds every new socket to the VPN adapter's addresses.</summary>
    /// <param name="ipv4">The adapter's IPv4 address.</param>
    /// <param name="ipv6">
    /// The adapter's IPv6 address, or null. Only a global unicast (2000::/3) or unique-local (fc00::/7)
    /// address is accepted, never a link-local, loopback, multicast or unspecified one. Temporary
    /// addresses must be filtered out before they get here.
    /// </param>
    /// <exception cref="ArgumentException">An address is of the wrong kind.</exception>
    public void SetBound(IPAddress ipv4, IPAddress? ipv6) {
        ArgumentNullException.ThrowIfNull(ipv4);

        if (!IsBindableIPv4(ipv4)) {
            throw new ArgumentException($"{ipv4} is not an IPv4 unicast address.", nameof(ipv4));
        }

        if (ipv6 is not null && !IsBindableIPv6(ipv6)) {
            throw new ArgumentException(
                $"{ipv6} is neither a global unicast nor a unique-local IPv6 address.",
                nameof(ipv6)
            );
        }

        Update(BindMode.Bound, ipv4, ipv6);
    }

    /// <summary>
    /// Whether <paramref name="address"/> is an IPv6 address the kill switch binds to: global unicast
    /// (2000::/3) or unique-local (fc00::/7), which some VPNs give their tunnel. Link-local (fe80::/10),
    /// loopback, multicast and the unspecified address are never bound.
    /// </summary>
    internal static bool IsBindableIPv6(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetworkV6 && (IsGlobalUnicast(address) || IsUniqueLocal(address));

    /// <summary>Whether <paramref name="address"/> is an IPv6 global unicast address (2000::/3).</summary>
    internal static bool IsGlobalUnicast(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetworkV6 && (address.GetAddressBytes()[0] & 0xE0) == 0x20;

    /// <summary>Whether <paramref name="address"/> is an IPv6 unique-local address (fc00::/7).</summary>
    internal static bool IsUniqueLocal(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetworkV6 && (address.GetAddressBytes()[0] & 0xFE) == 0xFC;

    /// <summary>
    /// Whether <paramref name="address"/> is an IPv4 address a socket can be bound to on purpose. The
    /// wildcard would mean "any address", which is exactly what binding must never become.
    /// </summary>
    private static bool IsBindableIPv4(IPAddress address) {
        if (address.AddressFamily != AddressFamily.InterNetwork
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.Broadcast)) {
            return false;
        }

        var first = address.GetAddressBytes()[0];
        return first is < 224 or > 239;
    }

    private void ThrowIfBlockedLocked() {
        if (_mode == BindMode.Blocked) {
            throw new BindingUnavailableException("VPN protection is blocking every connection.");
        }
    }

    private void Update(BindMode mode, IPAddress? ipv4, IPAddress? ipv6) {
        lock (_lock) {
            if (_mode == mode && Equals(_ipv4, ipv4) && Equals(_ipv6, ipv6)) {
                return;
            }

            _mode = mode;
            _ipv4 = ipv4;
            _ipv6 = ipv6;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
