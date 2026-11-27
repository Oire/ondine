namespace Oire.Ondine.Engine;

/// <summary>How many torrents may download and seed at once; 0 means no limit, and the rest wait as Queued.</summary>
internal sealed record RunLimits {
    /// <summary>No limit on either.</summary>
    public static readonly RunLimits None = new();

    /// <summary>The most torrents downloading at once; 0 (or less) means no limit.</summary>
    public int MaximumActiveDownloads { get; init; }

    /// <summary>The most torrents seeding at once; 0 (or less) means no limit.</summary>
    public int MaximumActiveSeeds { get; init; }
}
