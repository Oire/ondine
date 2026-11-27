using System.Net;
using System.Net.Sockets;
using MonoTorrent.Connections;
using ReusableTasks;

namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// Opens outgoing peer connections from the address <see cref="BindAddress"/> gives at the moment of
/// each connection. It replaces MonoTorrent's <c>SocketConnector</c>, which never binds.
/// </summary>
internal sealed class BoundSocketConnector(BindAddress bindAddress): ISocketConnector {
    /// <summary>Connects to the peer at <paramref name="uri"/> (<c>ipv4://</c> or <c>ipv6://</c>).</summary>
    /// <exception cref="BindingUnavailableException">
    /// There is no address to bind to. It is thrown before any socket is created.
    /// </exception>
    public async ReusableTask<Socket> ConnectAsync(Uri uri, CancellationToken token) {
        ArgumentNullException.ThrowIfNull(uri);
        var remote = IPAddress.Parse(uri.Host);
        var local = bindAddress.For(remote.AddressFamily);
        var socket = new Socket(remote.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

        try {
            socket.Bind(new IPEndPoint(local, 0));
            await socket.ConnectAsync(remote, uri.Port, token).ConfigureAwait(false);
        } catch {
            socket.Dispose();
            throw;
        }

        return socket;
    }
}
