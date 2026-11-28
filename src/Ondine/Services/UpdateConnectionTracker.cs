using System.Net.Sockets;
using Oire.Ondine.Engine.Binding;
using Serilog;

namespace Oire.Ondine.Services;

/// <summary>
/// Makes the HTTP clients the update check and the installer's download use: each opens its connections from the
/// address <see cref="BindAddress"/> gives at the moment of connecting, and every connection still open is closed
/// when that address changes. A download started before VPN protection was turned on, or before the VPN's address
/// changed, is cut rather than going on over its old connection.
/// </summary>
/// <remarks>
/// NetSparkle keeps the installer's <see cref="HttpClient"/> for the whole download and reads the body as it comes,
/// so neither swapping handlers nor disposing of one would stop a request already running: only closing its
/// connection does. A connection that was still being opened when the address changed is closed as soon as it's open,
/// and its request fails. All members are thread-safe.
/// </remarks>
internal sealed class UpdateConnectionTracker: IDisposable {
    private static readonly ILogger Logger = Log.ForContext<UpdateConnectionTracker>();

    private readonly BindAddress _bindAddress;
    private readonly Lock _lock = new();
    private readonly List<Stream> _open = [];

    // Counts the changes of the bind address, so a connection opened across one is known.
    private long _generation;
    private bool _disposed;

    public UpdateConnectionTracker(BindAddress bindAddress) {
        _bindAddress = bindAddress ?? throw new ArgumentNullException(nameof(bindAddress));
        _bindAddress.Changed += OnBindAddressChanged;
    }

    /// <summary>How many of the connections are open now; for tests.</summary>
    internal int OpenCount {
        get {
            lock (_lock) {
                ForgetClosedLocked();
                return _open.Count;
            }
        }
    }

    /// <summary>A client whose connections are bound, and closed when the bind address changes.</summary>
    /// <exception cref="ObjectDisposedException">The tracker was disposed of.</exception>
    public HttpClient CreateClient() {
        lock (_lock) {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        var handler = HttpHandlerHolder.CreateHandler(_bindAddress, AddressFamily.Unspecified);
        var connect = handler.ConnectCallback!;
        handler.ConnectCallback = (context, token) => ConnectAsync(connect, context, token);
        return new HttpClient(handler, disposeHandler: true);
    }

    /// <summary>Closes the connections still open; the clients made before can't open new ones.</summary>
    public void Dispose() {
        lock (_lock) {
            if (_disposed) {
                return;
            }

            _disposed = true;
        }

        _bindAddress.Changed -= OnBindAddressChanged;
        CloseAll("the update service closed");
    }

    private async ValueTask<Stream> ConnectAsync(
        Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> connect,
        SocketsHttpConnectionContext context,
        CancellationToken token
    ) {
        long generation;
        lock (_lock) {
            ObjectDisposedException.ThrowIf(_disposed, this);
            generation = _generation;
        }

        var stream = await connect(context, token).ConfigureAwait(false);
        lock (_lock) {
            if (!_disposed && generation == _generation) {
                ForgetClosedLocked();
                _open.Add(stream);
                return stream;
            }
        }

        // Opened from an address that may no longer be the one to use.
        await stream.DisposeAsync().ConfigureAwait(false);
        throw new IOException("The bind address changed while the connection was being opened.");
    }

    private void OnBindAddressChanged(object? sender, EventArgs e) =>
        CloseAll($"the bind address changed to {_bindAddress.Mode}", addressChanged: true);

    private void CloseAll(string reason, bool addressChanged = false) {
        Stream[] open;
        lock (_lock) {
            if (addressChanged) {
                _generation++;
            }

            ForgetClosedLocked();
            open = [.. _open];
            _open.Clear();
        }

        foreach (var stream in open) {
            try {
                stream.Dispose();
            } catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) {
                Logger.Debug(ex, "An update connection couldn't be closed cleanly");
            }
        }

        if (open.Length > 0) {
            Logger.Information("Closed {Count} update connections: {Reason}", open.Length, reason);
        }
    }

    // A stream that can't be read any more was closed by its connection: there's nothing left to close.
    private void ForgetClosedLocked() => _open.RemoveAll(static stream => !stream.CanRead);
}
