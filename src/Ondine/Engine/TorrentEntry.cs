using MonoTorrent.Client;

namespace Oire.Ondine.Engine;

/// <summary>
/// One torrent <see cref="TorrentService"/> keeps: MonoTorrent's manager and Ondine's own state for it.
/// The flags change only under the service's lock; snapshots read them from any thread.
/// </summary>
internal sealed class TorrentEntry {
    private volatile bool _userPaused;
    private volatile string? _noSpaceError;

    public TorrentEntry(string id, TorrentManager manager, DateTimeOffset added) {
        Id = id;
        Manager = manager;
        Added = added;
    }

    /// <summary>The info hash in lower-case hexadecimal.</summary>
    public string Id { get; }

    public TorrentManager Manager { get; }

    /// <summary>When the torrent was added.</summary>
    public DateTimeOffset Added { get; }

    /// <summary>Whether the user paused it.</summary>
    public bool UserPaused {
        get => _userPaused;
        set => _userPaused = value;
    }

    /// <summary>
    /// The text of Ondine's lack-of-space stop, or null. MonoTorrent can't be put into its own Error state
    /// from outside, so this is Ondine's own hold.
    /// </summary>
    public string? NoSpaceError {
        get => _noSpaceError;
        set => _noSpaceError = value;
    }

    /// <summary>Whether Ondine means it to run: neither paused by the user nor held for space or by an error.</summary>
    public bool WantsToRun => !UserPaused && NoSpaceError is null && Manager.State != TorrentState.Error;
}
