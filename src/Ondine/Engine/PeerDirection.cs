namespace Oire.Ondine.Engine;

/// <summary>Who opened a peer connection.</summary>
internal enum PeerDirection {
    /// <summary>Ondine connected to the peer.</summary>
    Outgoing,

    /// <summary>The peer connected to Ondine.</summary>
    Incoming,
}
