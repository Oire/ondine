using static Oire.Ondine.Engine.EngineText;

namespace Oire.Ondine.Engine;

/// <summary>A torrent that doesn't fit on its drive: how much it needs and how much is free.</summary>
/// <param name="BytesNeeded">The bytes still to download.</param>
/// <param name="BytesFree">The bytes free for this torrent, after what earlier torrents still need.</param>
/// <param name="Drive">The drive, such as <c>D:</c>.</param>
internal sealed record DiskSpaceShortage(long BytesNeeded, long BytesFree, string Drive) {
    /// <summary>The error text, such as "Not enough disk space: needs 18 GB, 7 GB free on D:".</summary>
    public string Describe() =>
        _("Not enough disk space: needs {0}, {1} free on {2}", Size(BytesNeeded), Size(BytesFree), Drive);
}
