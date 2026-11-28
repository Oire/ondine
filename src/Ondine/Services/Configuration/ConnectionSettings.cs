namespace Oire.Ondine.Services.Configuration;

/// <summary>The Connection page of Settings.</summary>
internal sealed record ConnectionSettings {
    /// <summary>The highest port number.</summary>
    public const int MaximumPort = 65535;

    /// <summary>The port incoming connections arrive on; 0 lets the system pick one.</summary>
    public int Port { get; set; }

    /// <summary>The most peer connections open at once, over every torrent.</summary>
    public int MaxConnections { get; set; } = 200;

    /// <summary>The download limit in KB/s; 0 means unlimited.</summary>
    public int DownloadLimitKBps { get; set; }

    /// <summary>The upload limit in KB/s; 0 means unlimited.</summary>
    public int UploadLimitKBps { get; set; }

    /// <summary>How many torrents download at once; 0 means no limit, and the rest wait as Queued.</summary>
    public int MaxActiveDownloads { get; set; }

    /// <summary>How many torrents seed at once; 0 means no limit, and the rest wait as Queued.</summary>
    public int MaxActiveSeeds { get; set; }

    /// <summary>Whether torrents pause while Windows reports the connection as metered.</summary>
    public bool PauseOnMetered { get; set; } = true;

    public SeedingGoalSettings SeedingGoal { get; set; } = new();
}
