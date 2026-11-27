namespace Oire.Ondine.Engine;

/// <summary>
/// The engine's own options, mapped from the user's settings by <c>SettingsMapper</c>, so nothing in
/// <c>Engine/</c> depends on how settings are stored.
/// </summary>
internal sealed record EngineOptions {
    /// <summary>The port incoming peer connections and DHT listen on; 0 lets the system pick one.</summary>
    public int Port { get; init; }

    /// <summary>The most peer connections open at once, over every torrent.</summary>
    public int MaximumConnections { get; init; } = 200;

    /// <summary>The download limit in bytes per second; 0 means unlimited.</summary>
    public int MaximumDownloadRate { get; init; }

    /// <summary>The upload limit in bytes per second; 0 means unlimited.</summary>
    public int MaximumUploadRate { get; init; }

    /// <summary>Whether DHT runs. On by default; tests turn it off so nothing reaches the internet.</summary>
    public bool EnableDht { get; init; } = true;

    /// <summary>
    /// Whether files take their full size on disk when they're created, and torrents that don't fit on
    /// their drive are refused (the setting "Reserve disk space when adding").
    /// </summary>
    public bool ReserveDiskSpace { get; init; } = true;
}
