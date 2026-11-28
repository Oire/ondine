using System.Net;
using MonoTorrent;
using MonoTorrent.Connections;
using MonoTorrent.Connections.Peer;

namespace Oire.Ondine.Engine.Binding;

/// <summary>
/// Local peer discovery that does nothing. MonoTorrent's announces on every network adapter, which
/// binding to one adapter rules out, so Ondine never uses it, and this one is registered so it can't
/// start even by mistake.
/// </summary>
internal sealed class NullLocalPeerDiscovery: ILocalPeerDiscovery {
    public event EventHandler<LocalPeerFoundEventArgs> PeerFound {
        add { }
        remove { }
    }

    public event EventHandler<EventArgs> StatusChanged {
        add { }
        remove { }
    }

    public TimeSpan MinimumAnnounceInternal => TimeSpan.MaxValue;

    public TimeSpan AnnounceInternal => TimeSpan.MaxValue;

    public ListenerStatus Status => ListenerStatus.NotListening;

    public Task Announce(InfoHash infoHash, IPEndPoint listeningPort) => Task.CompletedTask;

    public void Start() {
    }

    public void Stop() {
    }
}
