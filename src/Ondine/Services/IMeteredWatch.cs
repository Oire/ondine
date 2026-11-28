namespace Oire.Ondine.Services;

/// <summary>
/// Turns "Pause on metered networks" on or off: what the Settings dialog changes, and what tests fake.
/// </summary>
internal interface IMeteredWatch {
    /// <summary>
    /// Turned on while the connection is metered, holds the torrents at once; turned off, releases every torrent
    /// it held.
    /// </summary>
    Task ConfigureAsync(bool pauseOnMetered);
}
