using NetSparkleUpdater;

namespace Oire.Ondine.Services;

/// <summary>An update the appcast offers, as the Update available dialog shows it.</summary>
internal sealed record UpdateInfo {
    /// <summary>The new version: "1.0.1.12".</summary>
    public required string Version { get; init; }

    /// <summary>What changed, as plain text a screen reader reads line by line; empty when there are no notes.</summary>
    public required string ReleaseNotes { get; init; }

    /// <summary>The size of the installer in bytes, or 0 when the appcast doesn't say.</summary>
    public long Size { get; init; }

    /// <summary>The appcast item the update came from, which <see cref="UpdateService"/> downloads; null in tests.</summary>
    internal AppCastItem? Item { get; init; }
}
