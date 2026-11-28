using System.Net;
using System.Net.Sockets;
using Serilog;

namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// Owns the HTTP handlers every tracker and web seed request goes through. Each handler opens its
/// connections from the address <see cref="BindAddress"/> gives at the moment of connecting, and every
/// change of <see cref="BindAddress"/> swaps in fresh handlers and disposes of the old ones, so no
/// pooled connection outlives a rebind.
/// </summary>
/// <remarks>
/// MonoTorrent disposes of its <see cref="HttpClient"/> after every tracker request, so clients are
/// built on these handlers with <c>disposeHandler: false</c> and the holder keeps the handlers. A
/// request still running on a handler that was swapped out fails, which is the safe outcome.
/// </remarks>
internal sealed class HttpHandlerHolder: IDisposable {
    /// <summary>How long a pooled connection lives at most, as a safety net behind the swaps.</summary>
    internal static readonly TimeSpan PooledConnectionLifetime = TimeSpan.FromMinutes(1);

    private static readonly ILogger Logger = Log.ForContext<HttpHandlerHolder>();
    private readonly BindAddress _bindAddress;
    private HttpHandlerSet _current;
    private bool _disposed;

    public HttpHandlerHolder(BindAddress bindAddress) {
        _bindAddress = bindAddress ?? throw new ArgumentNullException(nameof(bindAddress));
        _current = CreateHandlers();
        _bindAddress.Changed += OnBindAddressChanged;
    }

    /// <summary>The handler for requests of any address family (web seeds).</summary>
    public HttpMessageHandler Current => For(AddressFamily.Unspecified);

    /// <summary>
    /// The handler for requests that must use <paramref name="family"/> (the IPv4 and IPv6 halves of an
    /// HTTP tracker), or any family for <see cref="AddressFamily.Unspecified"/>.
    /// </summary>
    public HttpMessageHandler For(AddressFamily family) {
        var handlers = Volatile.Read(ref _current);
        ObjectDisposedException.ThrowIf(_disposed, this);

        return family switch {
            AddressFamily.InterNetwork => handlers.IPv4,
            AddressFamily.InterNetworkV6 => handlers.IPv6,
            _ => handlers.Any,
        };
    }

    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _bindAddress.Changed -= OnBindAddressChanged;
        Volatile.Read(ref _current).Dispose();
    }

    private void OnBindAddressChanged(object? sender, EventArgs e) {
        if (_disposed) {
            return;
        }

        var old = Interlocked.Exchange(ref _current, CreateHandlers());
        old.Dispose();
        Logger.Debug("HTTP handlers replaced after the bind address changed to {Mode}", _bindAddress.Mode);
    }

    private HttpHandlerSet CreateHandlers() => new(
        CreateHandler(_bindAddress, AddressFamily.Unspecified),
        CreateHandler(_bindAddress, AddressFamily.InterNetwork),
        CreateHandler(_bindAddress, AddressFamily.InterNetworkV6));

    /// <summary>
    /// A handler that opens each connection from the address <paramref name="bindAddress"/> gives at the moment of
    /// connecting, for requests of <paramref name="family"/> (any family for <see cref="AddressFamily.Unspecified"/>).
    /// It goes to no proxy, and fails before the name lookup while <paramref name="bindAddress"/> is blocked. The
    /// update check uses one too, so it goes only through the VPN as well.
    /// </summary>
    internal static SocketsHttpHandler CreateHandler(BindAddress bindAddress, AddressFamily family) => new() {
        PooledConnectionLifetime = PooledConnectionLifetime,
        // A system proxy would carry tracker traffic somewhere the binding does not describe, so every
        // request goes straight out from the bound address, as peer traffic does.
        UseProxy = false,
        ConnectCallback = (context, token) => ConnectAsync(bindAddress, family, context.DnsEndPoint, token),
    };

    /// <summary>
    /// Resolves the host, then connects to each of its addresses in turn from the bound address of that
    /// address's family, skipping a family that has no bound address.
    /// </summary>
    private static async ValueTask<Stream> ConnectAsync(
        BindAddress bindAddress,
        AddressFamily family,
        DnsEndPoint endPoint,
        CancellationToken token
    ) {
        // Fail closed before anything, the name lookup included, when the kill switch is blocking.
        bindAddress.ThrowIfBlocked();

        var addresses = IPAddress.TryParse(endPoint.Host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(endPoint.Host, token).ConfigureAwait(false);
        Exception? lastError = null;

        foreach (var address in addresses) {
            if (family != AddressFamily.Unspecified && address.AddressFamily != family) {
                continue;
            }

            IPAddress local;

            try {
                local = bindAddress.For(address.AddressFamily);
            } catch (BindingUnavailableException ex) {
                lastError = ex;
                continue;
            }

            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

            try {
                socket.Bind(new IPEndPoint(local, 0));
                await socket.ConnectAsync(address, endPoint.Port, token).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            } catch (SocketException ex) {
                socket.Dispose();
                lastError = ex;
            } catch {
                socket.Dispose();
                throw;
            }
        }

        throw lastError ?? new SocketException((int)SocketError.HostNotFound);
    }
}
