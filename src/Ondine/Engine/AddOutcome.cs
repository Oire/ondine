namespace Oire.Ondine.Engine;

/// <summary>What happened to a torrent the user tried to add.</summary>
internal enum AddOutcome {
    Added,

    /// <summary>A torrent with the same info hash is already in the list.</summary>
    AlreadyPresent,

    /// <summary>Not a magnet link or torrent file Ondine can read, or its folder can't be used.</summary>
    Invalid,

    /// <summary>The wanted files don't fit in the free space of the folder's drive.</summary>
    NotEnoughSpace,
}
