namespace Oire.Ondine.Engine;

/// <summary>One peer a torrent is connected to, at the moment the list was read.</summary>
internal sealed record PeerDetails {
    /// <summary>
    /// Where the peer is: an address and port ("203.0.113.5:51413", "[2001:db8::1]:6881"), or the address of a
    /// web seed.
    /// </summary>
    public required string Address { get; init; }

    /// <summary>The peer's BitTorrent program, as its peer ID tells it, or an empty string when it's unknown.</summary>
    public string Client { get; init; } = "";

    /// <summary>Who opened the connection.</summary>
    public PeerDirection Direction { get; init; }

    /// <summary>How much of the torrent the peer has, from 0 to 1.</summary>
    public double Progress { get; init; }

    /// <summary>How fast Ondine receives from it, in bytes per second.</summary>
    public long DownloadRate { get; init; }

    /// <summary>How fast Ondine sends to it, in bytes per second.</summary>
    public long UploadRate { get; init; }

    /// <summary>Whether the peer has the whole torrent.</summary>
    public bool IsSeed { get; init; }
}
